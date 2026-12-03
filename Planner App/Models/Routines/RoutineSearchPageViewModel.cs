// Planner App/Models/Routines/RoutineSearchPageViewModel.cs
// MVC page/client shapes for routines. These projections carry display/request state across their
// layer boundary rather than representing database tables.

namespace Planner_App.Models.Routines;

/// <summary>
/// Shared routine-card display data, including its destination and regular or gym appearance.
/// </summary>
public sealed record RoutineCardViewModel(
    int Id,
    string Name,
    string TypeCode,
    DateTime CreatedOnUtc,
    DateTime? ModifiedOnUtc)
{
    public string DetailsUrl { get; init; } = $"/Routines/Details/{Id}";
}

/// <summary>
/// Search filters, routine cards, pagination and load failures rendered by the routine library page.
/// </summary>
public sealed class RoutineSearchPageViewModel
{
    public string? Name { get; init; }

    public string? TypeCode { get; init; }

    public IReadOnlyList<RoutineCardViewModel> Routines { get; init; } =
        Array.Empty<RoutineCardViewModel>();

    public int PageNumber { get; init; } = 1;

    public int TotalCount { get; init; }

    public int TotalPages { get; init; }

    public string? ErrorMessage { get; init; }

    public bool HasFilters =>
        !string.IsNullOrWhiteSpace(Name)
        || !string.IsNullOrWhiteSpace(TypeCode);

    public bool HasPreviousPage => PageNumber > 1;

    public bool HasNextPage => PageNumber < TotalPages;
}
