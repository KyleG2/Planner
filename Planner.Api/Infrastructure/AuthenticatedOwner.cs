// Planner.Api/Infrastructure/AuthenticatedOwner.cs
// Resolves planning ownership from a validated account claim rather than a caller-supplied
// identifier.

using System.Security.Claims;
using Planner.DataAccess.Abstractions;

namespace Planner.Api.Infrastructure;

/// <summary>
/// Resolves planning ownership from a validated account claim rather than a caller-supplied
/// identifier.
/// </summary>
public sealed class AuthenticatedOwner(IHttpContextAccessor context) : IPlannerOwner
{
    public Guid Id => context.HttpContext?.User.Identity?.IsAuthenticated == true &&
        Guid.TryParse(context.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id != Guid.Empty
        ? id : throw new UnauthorizedAccessException("Sign in to access your planner.");
}
