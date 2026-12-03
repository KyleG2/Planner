// Tests/ProductionHosting/Program.cs
// Local production-configuration and shared-key checks using temporary certificates. Does not launch
// or provision the deployed website.

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Planner.Identity;

var count = 0;
// Fails the harness immediately when the stated invariant is false.
void Check(bool value, string description) { if (!value) throw new Exception(description); Console.WriteLine("PASS " + description); count++; }
// Checks that the supplied invalid operation is rejected rather than silently accepted.
void Reject(Action action, string description)
{
    try { action(); } catch (InvalidOperationException) { Check(true, description); return; }
    throw new Exception("Was not rejected: " + description);
}
var directory = Path.Combine(Path.GetTempPath(), "planner-production-tests-" + Guid.NewGuid());
Directory.CreateDirectory(directory);
try
{
    var first = Certificate("first"); var second = Certificate("second");
    // Builds explicit production configuration using the temporary certificate pair.
    Dictionary<string, string?> Settings((string Cert, string Key) cert) => new()
    {
        ["ConnectionStrings:PlannerDb"] = "Server=localhost;Database=Unused;Encrypt=True;TrustServerCertificate=False",
        ["PlannerIdentity:KeyRingPath"] = Path.Combine(directory, "keys"),
        ["PlannerIdentity:CertificatePath"] = cert.Cert, ["PlannerIdentity:CertificateKeyPath"] = cert.Key,
        ["PlannerHosting:BehindTailscale"] = "true"
    };
    // Builds a minimal production service provider using the supplied configuration values.
    ServiceProvider Provider(Dictionary<string, string?> values)
    {
        var services = new ServiceCollection(); services.AddLogging();
        services.AddPlannerIdentity(new ConfigurationBuilder().AddInMemoryCollection(values).Build(), new TestEnvironment());
        return services.BuildServiceProvider();
    }
    string payload;
    using (var web = Provider(Settings(first)))
        payload = web.GetRequiredService<IDataProtectionProvider>().CreateProtector("shared-cookie-test").Protect("private account payload");
    Check(Directory.GetFiles(Path.Combine(directory, "keys"), "*.xml").All(path => File.ReadAllText(path).Contains("encryptedSecret")), "persisted login keys are certificate encrypted");
    using (var api = Provider(Settings(first)))
        Check(api.GetRequiredService<IDataProtectionProvider>().CreateProtector("shared-cookie-test").Unprotect(payload) == "private account payload", "another host can decrypt shared keys after restart");
    var demoSettings = Settings(first);
    demoSettings["PlannerDemo:Enabled"] = "true";
    demoSettings["ConnectionStrings:PlannerDb"] = "Server=localhost;Database=Planner_DemoTest;Encrypt=True;TrustServerCertificate=False";
    string demoPayload;
    using (var demo = Provider(demoSettings))
    {
        var isolated = demo.GetRequiredService<IDataProtectionProvider>().CreateProtector("shared-cookie-test");
        try { isolated.Unprotect(payload); throw new Exception("Normal ticket crossed into demo protection."); }
        catch (CryptographicException) { Check(true, "demo protection cannot decrypt a normal-account payload even with a shared key directory"); }
        demoPayload = isolated.Protect("temporary visitor payload");
    }
    using (var demoApi = Provider(demoSettings))
        Check(demoApi.GetRequiredService<IDataProtectionProvider>().CreateProtector("shared-cookie-test").Unprotect(demoPayload) == "temporary visitor payload", "demo website and API share their own protected payloads");
    if (!OperatingSystem.IsWindows())
        Check(Directory.GetFiles(Path.Combine(directory, "keys"), "*.xml").All(path =>
            OperatingSystem.IsWindows() || File.GetUnixFileMode(path) == (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead)),
            "Unix keys are group readable without access for other users");
    else Console.WriteLine("SKIP Unix file permissions require the Linux rehearsal.");
    var repositoryDirectory = new DirectoryInfo(Path.Combine(directory, "repository"));
    var repository = new SharedKeyFileRepository(repositoryDirectory, NullLoggerFactory.Instance);
    repository.StoreElement(new XElement("test", "atomic value"), "../../outside");
    Check(repository.GetAllElements().Single().Value == "atomic value" && repositoryDirectory.GetFiles("*.xml").Length == 1,
        "key repository confines unsafe names and round-trips XML");
    repository.StoreElement(new XElement("test", "original"), "fixed");
    try { repository.StoreElement(new XElement("test", "replacement"), "fixed"); throw new Exception("Overwrote a key."); }
    catch (IOException) { }
    Check(XElement.Load(Path.Combine(repositoryDirectory.FullName, "fixed.xml")).Value == "original" && repositoryDirectory.GetFiles("*.tmp").Length == 0,
        "failed publication preserves an existing key and cleans its temporary file");
    var rotated = Settings(second);
    rotated["PlannerIdentity:PreviousCertificates:0:CertificatePath"] = first.Cert;
    rotated["PlannerIdentity:PreviousCertificates:0:CertificateKeyPath"] = first.Key;
    using (var provider = Provider(rotated))
    {
        Check(provider.GetRequiredService<IDataProtectionProvider>().CreateProtector("shared-cookie-test").Unprotect(payload) == "private account payload", "certificate rotation preserves old login payloads");
        provider.GetRequiredService<IKeyManager>().CreateNewKey(DateTimeOffset.UtcNow.AddSeconds(-1), DateTimeOffset.UtcNow.AddDays(90));
    }
    using (var restarted = Provider(rotated))
    {
        var protector = restarted.GetRequiredService<IDataProtectionProvider>().CreateProtector("shared-cookie-test");
        Check(protector.Unprotect(protector.Protect("new key")) == "new key", "rotated keys survive reloading the key ring");
    }
    var noCert = Settings(first); noCert.Remove("PlannerIdentity:CertificatePath");
    Reject(() => Provider(noCert), "production refuses missing key protection");
    var noPath = Settings(first); noPath.Remove("PlannerIdentity:KeyRingPath");
    Reject(() => Provider(noPath), "production refuses temporary key storage");
    foreach (var connection in new[] { "Server=localhost;Encrypt=False", "Server=localhost;Encrypt=True;TrustServerCertificate=True" })
    {
        var unsafeSettings = Settings(first); unsafeSettings["ConnectionStrings:PlannerDb"] = connection;
        Reject(() => Provider(unsafeSettings), "production rejects unverified database transport");
    }
    foreach(var proxySetting in new[]{"PlannerHosting:BehindTailscale","PlannerHosting:BehindReverseProxy"})
    foreach (var (peer, enabled, scheme, client) in new[]
    {
        ("127.0.0.1", true, "https", "100.64.0.9"), ("::1", true, "https", "100.64.0.9"),
        ("203.0.113.2", true, "http", "203.0.113.2"), ("127.0.0.1", false, "http", "127.0.0.1")
    })
    {
        var values = new Dictionary<string,string?> { [proxySetting] = enabled.ToString() };
        var services = new ServiceCollection(); services.AddPlannerProxy(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        using var provider = services.BuildServiceProvider();
        var context = new DefaultHttpContext(); context.Request.Scheme = "http"; context.Request.Host = new HostString("planner.example.ts.net");
        context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        context.Request.Headers["X-Forwarded-Proto"] = "https"; context.Request.Headers["X-Forwarded-For"] = "100.64.0.9";
        context.Request.Headers["X-Forwarded-Host"] = "evil.example";
        var middleware = new ForwardedHeadersMiddleware(_ => Task.CompletedTask, NullLoggerFactory.Instance, provider.GetRequiredService<IOptions<ForwardedHeadersOptions>>());
        await middleware.Invoke(context);
        Check(context.Request.Scheme == scheme && context.Connection.RemoteIpAddress!.ToString() == client, $"forwarding boundary: {peer}, enabled={enabled}");
        Check(context.Request.Host.Host == "planner.example.ts.net", "forwarded host cannot change the destination hostname");
    }
    Console.WriteLine($"{count} production configuration checks passed.");

    // Creates a temporary self-signed PEM certificate/key pair for shared key-ring checks.
    (string Cert, string Key) Certificate(string name)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=" + name, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        var certPath = Path.Combine(directory, name + ".crt"); var keyPath = Path.Combine(directory, name + ".key");
        File.WriteAllText(certPath, certificate.ExportCertificatePem()); File.WriteAllText(keyPath, rsa.ExportPkcs8PrivateKeyPem());
        return (certPath, keyPath);
    }
}
finally { Directory.Delete(directory, recursive: true); }

/// <summary>
/// Minimal host environment used to verify production configuration without launching either web
/// application.
/// </summary>
sealed class TestEnvironment : IHostEnvironment
{
    public string EnvironmentName { get; set; } = Environments.Production;
    public string ApplicationName { get; set; } = "Planner";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
