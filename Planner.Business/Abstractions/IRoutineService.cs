// Planner.Business/Abstractions/IRoutineService.cs
// IRoutineService boundary shared by business-facing repositories and their SQL infrastructure
// implementation.

using Planner.Business.Models.Routines;

namespace Planner.Business.Abstractions;

/// <summary>
/// Coordinates routine business rules independently of HTTP and user-interface
/// concerns.
/// </summary>
public interface IRoutineService
{
    /// <summary>
    /// Creates a regular or gym routine after validating its name and immutable kind.
    /// </summary>
    Task<int> CreateAsync(string name, string typeCode, CancellationToken cancellationToken = default);
    /// <summary>
    /// Validates and applies a single editor command against the routine version supplied by the
    /// caller.
    /// </summary>
    Task ApplyEditAsync(int id, RoutineEdit edit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a page of routines after normalizing and validating the search input.
    /// </summary>
    Task<RoutineSearchResult> SearchAsync(
        RoutineSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a routine and its items, or returns <see langword="null"/> if it does not exist.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The ID is less than one.</exception>
    Task<RoutineGetByIdModel?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);
}
