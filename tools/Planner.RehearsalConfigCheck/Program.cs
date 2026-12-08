// Validates a private rehearsal configuration supplied on stdin. Never prints its contents.
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

try
{
    if (args.Length != 2 || args[0] is not ("web" or "api")) throw new InvalidOperationException();
    var match = Regex.Match(args[1], @"^Planner_Rehearsal_(20[0-9]{6}_[0-9]{6})_AppTest$", RegexOptions.CultureInvariant);
    if (!match.Success) throw new InvalidOperationException();
    var json = await Console.In.ReadToEndAsync();
    if (json.Length > 100_000) throw new InvalidOperationException();
    using var document = JsonDocument.Parse(json);
    var root = document.RootElement;
    if (root.GetProperty("AllowedHosts").GetString() != "localhost;127.0.0.1" ||
        root.GetProperty("PlannerDemo").GetProperty("Enabled").GetBoolean())
        throw new InvalidOperationException();
    var strings = root.GetProperty("ConnectionStrings");
    var planner = new SqlConnectionStringBuilder(strings.GetProperty("PlannerDb").GetString());
    var identity = new SqlConnectionStringBuilder(strings.GetProperty("PlannerIdentity").GetString());
    var expectedUser = (args[0] == "web" ? "PlannerRehearsalWeb_" : "PlannerRehearsalApi_") + match.Groups[1].Value;
    if (!string.Equals(planner.DataSource, "tcp:localhost,1433", StringComparison.OrdinalIgnoreCase) ||
        planner.InitialCatalog != args[1] || planner.UserID != expectedUser || planner.IntegratedSecurity ||
        planner.TrustServerCertificate || planner.Encrypt == SqlConnectionEncryptOption.Optional ||
        planner.FailoverPartner.Length != 0 || planner.AttachDBFilename.Length != 0 ||
        planner.Password.Length is < 24 or > 128 || planner.ConnectionString != identity.ConnectionString)
        throw new InvalidOperationException();
    var protection = root.GetProperty("PlannerIdentity");
    if (protection.GetProperty("KeyRingPath").GetString() != "/opt/planner-rehearsal-shared/" + match.Groups[1].Value + "/keys" ||
        protection.GetProperty("CertificatePath").GetString() != "/etc/planner/login-keys/protection.crt" ||
        protection.GetProperty("CertificateKeyPath").GetString() != "/etc/planner/login-keys/protection.key")
        throw new InvalidOperationException();
    var endpoints = root.GetProperty("Kestrel").GetProperty("Endpoints");
    if (endpoints.EnumerateObject().Count() != 1) throw new InvalidOperationException();
    if (args[0] == "web")
    {
        if (endpoints.GetProperty("Http").GetProperty("Url").GetString() != "http://127.0.0.1:59293" ||
            root.GetProperty("PlannerApi").GetProperty("BaseUrl").GetString() != "https://127.0.0.1:59291/" ||
            !root.GetProperty("PlannerHosting").GetProperty("BehindReverseProxy").GetBoolean())
            throw new InvalidOperationException();
    }
    else
    {
        var https = endpoints.GetProperty("Https");
        var certificate = https.GetProperty("Certificate");
        if (https.GetProperty("Url").GetString() != "https://127.0.0.1:59291" ||
            certificate.GetProperty("Path").GetString() != "/etc/planner/api-tls/server.crt" ||
            certificate.GetProperty("KeyPath").GetString() != "/etc/planner/api-tls/server.key")
            throw new InvalidOperationException();
    }
    Console.WriteLine("Isolated rehearsal configuration passed validation.");
}
catch (Exception)
{
    Console.Error.WriteLine("Rehearsal configuration validation failed; no settings were disclosed.");
    Environment.ExitCode = 1;
}
