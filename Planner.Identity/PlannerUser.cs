// Planner.Identity/PlannerUser.cs
// Identity account entity and EF account context. Planning rows use the same account GUID in OwnerId,
// while planner entities are persisted by stored-procedure repositories.

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Planner.Identity;

/// <summary>
/// Account identity whose GUID also owns private planning rows; disabling it invalidates access on
/// subsequent requests.
/// </summary>
public sealed class PlannerUser : IdentityUser<Guid>
{
    public bool IsEnabled { get; set; } = true;
}

/// <summary>
/// EF Core account store shared by MVC, the API and account administration; planning data uses
/// separate SQL repositories.
/// </summary>
public sealed class PlannerIdentityDbContext(DbContextOptions<PlannerIdentityDbContext> options)
    : IdentityDbContext<PlannerUser, IdentityRole<Guid>, Guid>(options)
{
    /// <summary>
    /// Builds the standard Identity model in the dedicated Identity database schema.
    /// </summary>
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("Identity");
    }
}
