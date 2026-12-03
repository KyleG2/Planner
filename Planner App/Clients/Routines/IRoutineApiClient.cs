// Planner App/Clients/Routines/IRoutineApiClient.cs
// MVC-to-API HTTP boundary. Defines MVC's HTTP boundary to the routine API, keeping API-host types
// out of the website project.

namespace Planner_App.Clients.Routines;

/// <summary>
/// Defines MVC's HTTP boundary to the routine API, keeping API-host types out of the website project.
/// </summary>
public interface IRoutineApiClient
{
    /// <summary>
    /// Posts a new routine definition and returns the acknowledged library ID.
    /// </summary>
    Task<int> CreateAsync(string name, string typeCode, CancellationToken cancellationToken = default);
    /// <summary>
    /// Posts one editor command with its displayed rowversion and preserves API validation or
    /// conflict details.
    /// </summary>
    Task ApplyEditAsync(int id, RoutineEditApiRequest edit, CancellationToken cancellationToken = default);
    /// <summary>
    /// Encodes optional search filters and loads one page of routine summaries.
    /// </summary>
    Task<RoutineSearchApiResponse> SearchAsync(
        string? name,
        string? typeCode,
        int page,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the full routine contract, retaining the rowversion and flat placements needed by MVC's
    /// nested view model.
    /// </summary>
    Task<RoutineGetByIdApiResponse> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default);
}
