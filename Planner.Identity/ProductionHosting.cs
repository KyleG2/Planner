// Planner.Identity/ProductionHosting.cs
// Shared private-configuration and production transport helpers for the web hosts. Keeps external
// secrets, trusted proxy headers and SQL TLS policy consistent.

using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Planner.Identity;

/// <summary>Settings shared by the two hosts; secrets live outside published releases.</summary>
public static class ProductionHosting
{
    /// <summary>
    /// Loads an explicitly configured private JSON file after defaults and requires explicit
    /// production host names.
    /// </summary>
    public static void AddPrivateConfiguration(this WebApplicationBuilder builder)
    {
        var path = Environment.GetEnvironmentVariable("PLANNER_CONFIG_FILE");
        if (!string.IsNullOrWhiteSpace(path))
            builder.Configuration.AddJsonFile(Path.GetFullPath(path), optional: false, reloadOnChange: false);
        if (!builder.Environment.IsDevelopment() &&
            (string.IsNullOrWhiteSpace(builder.Configuration["AllowedHosts"]) || builder.Configuration["AllowedHosts"]!.Split(';', StringSplitOptions.TrimEntries).Any(host => host.Contains('*'))))
            throw new InvalidOperationException("Set explicit AllowedHosts for each production host.");
    }

    /// <summary>
    /// Requires encrypted, certificate-validated planning and account SQL connections outside
    /// Development.
    /// </summary>
    public static void ValidateDatabaseTransport(IConfiguration config, IHostEnvironment environment)
    {
        if (environment.IsDevelopment()) return;
        foreach (var name in new[] { "PlannerDb", "PlannerIdentity" })
        {
            var value = config.GetConnectionString(name);
            if (value is null && name == "PlannerIdentity") continue;
            var connection = new SqlConnectionStringBuilder(value ?? throw new InvalidOperationException($"Configure {name}."));
            if (connection.Encrypt == SqlConnectionEncryptOption.Optional || connection.TrustServerCertificate)
                throw new InvalidOperationException($"{name} must use Encrypt=True (or Strict) and TrustServerCertificate=False outside Development.");
        }
    }

    /// <summary>
    /// Registers forwarded-header handling only for the configured loopback TLS proxy and limits
    /// trust to one hop.
    /// </summary>
    public static IServiceCollection AddPlannerProxy(this IServiceCollection services, IConfiguration configuration)
    {
        var behindProxy = configuration.GetValue<bool>("PlannerHosting:BehindTailscale")
            || configuration.GetValue<bool>("PlannerHosting:BehindReverseProxy");
        if (behindProxy)
            services.AddHttpsRedirection(options => options.HttpsPort = 443);
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            // Tailscale Serve/Caddy terminate HTTPS and connect to 127.0.0.1. Never trust
            // arbitrary X-Forwarded-* headers or enable ASPNETCORE_FORWARDEDHEADERS_ENABLED.
            options.ForwardedHeaders = behindProxy
                ? ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
                : ForwardedHeaders.None;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            options.KnownProxies.Add(IPAddress.Loopback);
            options.KnownProxies.Add(IPAddress.IPv6Loopback);
            options.ForwardLimit = 1;
        });
        return services;
    }
}
