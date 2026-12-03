// Planner.Identity/IdentitySetup.cs
// Shared account and cookie configuration loaded by both web hosts and account utilities. Matching
// application name, key ring and protection certificates let MVC cookies authenticate API calls.

using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography.X509Certificates;
using Planner.Identity.Demos;

namespace Planner.Identity;

/// <summary>
/// Configures the account store, shared login cookies, key protection and authenticated access for
/// both web hosts.
/// </summary>
public static class IdentitySetup
{
    /// <summary>
    /// Registers EF account storage, compatible ticket protection, per-request account validation,
    /// antiforgery and authenticated defaults.
    /// </summary>
    public static IServiceCollection AddPlannerIdentity(this IServiceCollection services, IConfiguration config,
        IHostEnvironment environment, bool api = false)
    {
        ProductionHosting.ValidateDatabaseTransport(config, environment);
        var demoOptions = DemoOptions.Read(config);
        services.AddSingleton(demoOptions);
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IDemoSessionStore, DemoSessionStore>();
        var connection = config.GetConnectionString("PlannerIdentity") ?? config.GetConnectionString("PlannerDb")
            ?? throw new InvalidOperationException("Configure ConnectionStrings:PlannerIdentity (or PlannerDb) for account storage.");
        services.AddDbContext<PlannerIdentityDbContext>(options => options.UseSqlServer(connection));
        services.AddIdentity<PlannerUser, IdentityRole<Guid>>(options =>
        {
            options.User.RequireUniqueEmail = false;
            options.Password.RequiredLength = 12;
            options.Password.RequireNonAlphanumeric = false;
            options.Password.RequireDigit = false;
            options.Password.RequireUppercase = false;
            options.Password.RequireLowercase = false;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.AllowedForNewUsers = true;
        }).AddEntityFrameworkStores<PlannerIdentityDbContext>().AddDefaultTokenProviders();
        var keyPath = config["PlannerIdentity:KeyRingPath"];
        if (string.IsNullOrWhiteSpace(keyPath))
        {
            if (!environment.IsDevelopment()) throw new InvalidOperationException("Set PlannerIdentity:KeyRingPath to a private shared key directory before running outside Development.");
            keyPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Planner", "IdentityKeys");
        }
        // Both hosts must use the same application discriminator and key ring, or the API cannot
        // decrypt the website's login ticket.
        var protection = services.AddDataProtection().SetApplicationName(demoOptions.Enabled ? "Planner.Demo.Identity.v1" : "Planner.Identity.v1")
            .PersistKeysToFileSystem(new DirectoryInfo(keyPath));
        var certificatePath = config["PlannerIdentity:CertificatePath"];
        if (!string.IsNullOrWhiteSpace(certificatePath))
        {
            services.AddOptions<KeyManagementOptions>().Configure<ILoggerFactory>((options, loggerFactory) =>
                options.XmlRepository = new SharedKeyFileRepository(new DirectoryInfo(keyPath), loggerFactory));
            var certificate = LoadCertificate(certificatePath, config["PlannerIdentity:CertificateKeyPath"]);
            protection.ProtectKeysWithCertificate(certificate);
            // Keep previous protection certificates available during rotation so tickets and older
            // key-ring entries remain decryptable.
            var certificates = config.GetSection("PlannerIdentity:PreviousCertificates").GetChildren()
                .Select(previous => LoadCertificate(previous["CertificatePath"]!, previous["CertificateKeyPath"]))
                .Prepend(certificate).ToArray();
            protection.UnprotectKeysWithAnyCertificate(certificates);
        }
        else if (environment.IsDevelopment() && OperatingSystem.IsWindows()) protection.ProtectKeysWithDpapi();
        else if (!environment.IsDevelopment()) throw new InvalidOperationException("Set PlannerIdentity:CertificatePath and CertificateKeyPath to protect the shared login keys outside Development.");
        // Validate the account on each host request so password resets, stamp changes and disabling
        // an account take effect without waiting for cookie expiry.
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "Planner.Account";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            options.LoginPath = "/Account/Login";
            options.AccessDeniedPath = "/Account/Denied";
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;
            // Validate stamps on both hosts, including server-to-server API requests.
            options.Events.OnValidatePrincipal = async context =>
            {
                if (context.Principal is not null && DemoTicket.IsDemo(context.Principal))
                {
                    await DemoAuthentication.ValidateAsync(context, api);
                    return;
                }
                await SecurityStampValidator.ValidatePrincipalAsync(context);
                if (context.Principal is not null)
                {
                    var users = context.HttpContext.RequestServices.GetRequiredService<UserManager<PlannerUser>>();
                    var user = await users.GetUserAsync(context.Principal);
                    if (user is null || !user.IsEnabled) context.RejectPrincipal();
                }
            };
            // An API authentication failure must remain a 401/403 response; a login redirect would
            // otherwise look like successful HTML to a JSON client.
            options.Events.OnRedirectToLogin = context =>
            {
                var demo = context.HttpContext.RequestServices.GetRequiredService<DemoOptions>().Enabled;
                var hadDemoCookie = context.Request.Cookies.ContainsKey("Planner.Account");
                if(api || context.Request.Headers["Sec-Fetch-Dest"]=="empty" ||
                    context.Request.Headers.Accept.ToString().Contains("application/json",StringComparison.OrdinalIgnoreCase))
                {
                    context.Response.StatusCode=401;
                    return demo
                        ? context.Response.WriteAsJsonAsync(new { detail=hadDemoCookie?"Your demo has ended. Start a fresh demo to continue.":"Start a demo to continue.", code=hadDemoCookie?"demo-expired":"demo-required" })
                        : context.Response.WriteAsJsonAsync(new { detail="Sign in again to continue. Your unsaved input has been kept." });
                }
                if(demo) { context.Response.Redirect(hadDemoCookie?"/Demo?expired=true":"/Demo"); return Task.CompletedTask; }
                context.Response.Redirect(context.RedirectUri);return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                if(api || context.Request.Headers["Sec-Fetch-Dest"]=="empty")
                { context.Response.StatusCode=403;return context.Response.WriteAsJsonAsync(new {detail="You do not have access to this page."}); }
                context.Response.Redirect(context.RedirectUri);return Task.CompletedTask;
            };
        });
        services.AddAntiforgery(options =>
        {
            options.HeaderName = "RequestVerificationToken";
            options.Cookie.Name = "Planner.Antiforgery";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        });
        services.AddAuthorization(options => options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        services.AddHttpContextAccessor();
        return services;
    }

    /// <summary>
    /// Loads a PEM certificate/private-key pair required to protect and share the login key ring.
    /// </summary>
    private static X509Certificate2 LoadCertificate(string path, string? keyPath)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(keyPath))
            throw new InvalidOperationException("Both the login-key certificate and its private key file are required.");
        var certificate = X509Certificate2.CreateFromPemFile(path, keyPath);
        if (!certificate.HasPrivateKey) throw new InvalidOperationException("The login-key certificate needs its private key.");
        return certificate;
    }
}
