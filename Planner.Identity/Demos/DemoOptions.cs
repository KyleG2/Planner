// Opt-in settings shared by the website and API. A separate database is mandatory, including in
// development, so enabling a public demo cannot accidentally expose the normal planner store.
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Planner.Identity.Demos;

/// <summary>Deployment settings for temporary, isolated visitor planners.</summary>
public sealed class DemoOptions
{
    public bool Enabled { get; set; }
    public int IdleMinutes { get; set; } = 30;
    public int LifetimeMinutes { get; set; } = 120;
    public int MaximumSessions { get; set; } = 20;
    public string TimeZoneId { get; set; } = "Europe/London";
    public string? SourceUrl { get; set; }
    /// <summary>Optional demo landing URL shown on the normal account login page.</summary>
    public string? EntryUrl { get; set; }
    /// <summary>Optional normal account login URL offered from the separate demo website.</summary>
    public string? SignInUrl { get; set; }

    /// <summary>Loads settings and fails closed if an enabled demo targets an ordinary database.</summary>
    public static DemoOptions Read(IConfiguration configuration)
    {
        var options = new DemoOptions();
        configuration.GetSection("PlannerDemo").Bind(options);
        foreach (var (name, value) in new[] { (nameof(EntryUrl), options.EntryUrl), (nameof(SignInUrl), options.SignInUrl) })
            if (!string.IsNullOrEmpty(value) &&
                (!Uri.TryCreate(value, UriKind.Absolute, out var link) || link.Scheme != "https" ||
                 !string.IsNullOrEmpty(link.UserInfo) || !string.IsNullOrEmpty(link.Fragment)))
                throw new InvalidOperationException($"PlannerDemo:{name} must be an absolute HTTPS URL without credentials or a fragment.");
        if (!options.Enabled) return options;
        if (options.IdleMinutes is < 1 or > 120 || options.LifetimeMinutes is < 1 or > 120
            || options.MaximumSessions is < 1 or > 100)
            throw new InvalidOperationException("Demo time limits must be 1–120 minutes and capacity 1–100 sessions.");
        var connection = new SqlConnectionStringBuilder(configuration.GetConnectionString("PlannerDb")
            ?? throw new InvalidOperationException("Configure the demo PlannerDb connection."));
        if (!IsDemoDatabase(connection.InitialCatalog))
            throw new InvalidOperationException("An enabled demo requires a separate database ending in _Demo or _DemoTest.");
        if (configuration.GetConnectionString("PlannerIdentity") is string identityText)
        {
            var identity = new SqlConnectionStringBuilder(identityText);
            if (!string.Equals(identity.DataSource, connection.DataSource, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(identity.InitialCatalog, connection.InitialCatalog, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Demo account storage must use the same dedicated demo database as PlannerDb.");
        }
        _ = TimeZoneInfo.FindSystemTimeZoneById(options.TimeZoneId);
        if (!string.IsNullOrEmpty(options.SourceUrl) &&
            (!Uri.TryCreate(options.SourceUrl, UriKind.Absolute, out var source) || source.Scheme != "https" || source.Host != "github.com" || !string.IsNullOrEmpty(source.UserInfo)))
            throw new InvalidOperationException("PlannerDemo:SourceUrl must be an HTTPS github.com repository URL.");
        return options;
    }

    /// <summary>Explicit naming boundary also checked by SQL provisioning and cleanup.</summary>
    public static bool IsDemoDatabase(string name) => name.EndsWith("_Demo", StringComparison.OrdinalIgnoreCase)
        || name.EndsWith("_DemoTest", StringComparison.OrdinalIgnoreCase);
}
