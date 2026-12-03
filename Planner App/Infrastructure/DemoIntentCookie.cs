// A short-lived, protected form intent survives a lost start/restart response. It contains no
// account cookie or planner content, and never replays any planner edit.
using Microsoft.AspNetCore.DataProtection;
using System.Text.Json;
using System.Security.Cryptography;

namespace Planner_App.Infrastructure;

/// <summary>Browser-bound recovery capability for anonymous demo provisioning.</summary>
public static class DemoIntentCookie
{
    private const string Name = "Planner.DemoIntent";
    private static ITimeLimitedDataProtector Protector(IDataProtectionProvider provider) => provider.CreateProtector("Planner.DemoIntent.v1").ToTimeLimitedDataProtector();

    /// <summary>Reads only a valid, unexpired server-issued intent.</summary>
    public static Intent? Read(HttpContext context, IDataProtectionProvider provider)
    {
        if (!context.Request.Cookies.TryGetValue(Name, out var cookie)) return null;
        try { return JsonSerializer.Deserialize<Intent>(Protector(provider).Unprotect(cookie)); }
        catch (Exception error) when (error is CryptographicException or JsonException or FormatException) { return null; }
    }

    /// <summary>Issues the intent before the visitor submits a form, enabling lost-response recovery.</summary>
    public static void Write(HttpContext context, IDataProtectionProvider provider, Intent intent) =>
        context.Response.Cookies.Append(Name, Protector(provider).Protect(JsonSerializer.Serialize(intent), TimeSpan.FromMinutes(15)),
            Options(context, TimeSpan.FromMinutes(15)));

    /// <summary>Removes a completed intent using the same path and security attributes.</summary>
    public static void Clear(HttpContext context) => context.Response.Cookies.Delete(Name, Options(context, null));

    private static CookieOptions Options(HttpContext context, TimeSpan? maxAge) => new()
    { HttpOnly = true, Secure = context.Request.IsHttps, SameSite = SameSiteMode.Strict, Path = "/Demo", IsEssential = true, MaxAge = maxAge };

    /// <summary>One random provisioning intent and the session it would replace, if any.</summary>
    public sealed record Intent(Guid CreationToken, Guid? PreviousSession);
}
