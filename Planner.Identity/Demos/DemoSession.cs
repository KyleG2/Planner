// Shared protected-ticket contract. Demo identities deliberately have no reusable password or
// registered Identity account; their owner GUID and session must both match a live server record.
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;

namespace Planner.Identity.Demos;

/// <summary>A server record for one visitor's private temporary planner.</summary>
public sealed record DemoSession(Guid Id, Guid OwnerId, DateTimeOffset StartedAtUtc,
    DateTimeOffset LastActiveAtUtc, DateTimeOffset ExpiresAtUtc, int IdleMinutes, string SeedVersion)
{
    public DateTimeOffset IdleExpiresAtUtc => LastActiveAtUtc.AddMinutes(IdleMinutes);
    public DateTimeOffset EndsAtUtc => IdleExpiresAtUtc < ExpiresAtUtc ? IdleExpiresAtUtc : ExpiresAtUtc;
}

/// <summary>Strict interpretation of demo claims at both web boundaries.</summary>
public static class DemoTicket
{
    public const string Claim = "planner:demo-session";
    public const string ContextKey = "Planner.DemoSession";
    public const string UnavailableKey = "Planner.DemoUnavailable";

    /// <summary>Distinguishes even malformed demo tickets from normal Identity accounts.</summary>
    public static bool IsDemo(ClaimsPrincipal principal) => principal.HasClaim(c => c.Type == Claim);

    /// <summary>Accepts exactly one valid session and owner; conflicting claims fail closed.</summary>
    public static bool TryRead(ClaimsPrincipal principal, out Guid session, out Guid owner)
    {
        session = owner = Guid.Empty;
        var sessions = principal.FindAll(Claim).ToArray();
        var owners = principal.FindAll(ClaimTypes.NameIdentifier).ToArray();
        return sessions.Length == 1 && owners.Length == 1
            && Guid.TryParse(sessions[0].Value, out session) && session != Guid.Empty
            && Guid.TryParse(owners[0].Value, out owner) && owner != Guid.Empty
            && owner != Guid.Parse("00000000-0000-0000-0000-000000000001");
    }

    /// <summary>Creates a password-free principal after the seed transaction succeeds.</summary>
    public static ClaimsPrincipal Create(DemoSession session) => new(new ClaimsIdentity([
        new(ClaimTypes.NameIdentifier, session.OwnerId.ToString()), new(ClaimTypes.Name, "Demo visitor"),
        new(Claim, session.Id.ToString()), new(ClaimTypes.Role, "Demo")], IdentityConstants.ApplicationScheme));
}
