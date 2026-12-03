// Planner.Business/Services/RoutineService.cs
// Routine query use cases and shared service dependencies. RoutineService.Editing.cs supplies the
// other half of this partial class for creation and editor commands.

using Planner.Business.Abstractions;
using Planner.Business.Models.Routines;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Routines;

namespace Planner.Business.Services;

/// <summary>
/// Implements routine use cases without depending on API or MVC types.
/// </summary>
public sealed partial class RoutineService : IRoutineService
{
    private const int MaximumNameLength = 150;
    private const int MaximumTypeCodeLength = 50;
    private const int MaximumPageSize = 100;

    private readonly IRoutineRepository _routineRepository;
    private readonly IRoutineEditorRepository _editorRepository;
    private readonly PlanTreeService? _planTrees;

    /// <summary>
    /// Receives routine persistence and editor dependencies plus optional timing validation for
    /// regular-routine reorders.
    /// </summary>
    public RoutineService(IRoutineRepository routineRepository, IRoutineEditorRepository editorRepository, PlanTreeService? planTrees = null)
    {
        ArgumentNullException.ThrowIfNull(routineRepository);
        _routineRepository = routineRepository;
        _editorRepository = editorRepository;
        _planTrees = planTrees;
    }

    /// <inheritdoc/>
    public async Task<RoutineSearchResult> SearchAsync(
        RoutineSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        if (criteria.PageNumber < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(criteria),
                "The page number must be at least one.");
        }

        if (criteria.PageSize < 1 || criteria.PageSize > MaximumPageSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(criteria),
                $"The page size must be between 1 and {MaximumPageSize}.");
        }

        var normalizedName = NormalizeWhitespace(
            criteria.Name,
            MaximumNameLength,
            nameof(criteria.Name));

        var normalizedTypeCode = NormalizeWhitespace(
            criteria.TypeCode,
            MaximumTypeCodeLength,
            nameof(criteria.TypeCode));

        var dataResult = await _routineRepository.SearchAsync(
            new RoutineSearchCriteriaData(
                normalizedName,
                normalizedTypeCode,
                criteria.PageNumber,
                criteria.PageSize),
            cancellationToken);

        var items = dataResult.Items
            .Select(item => new RoutineSummary(
                item.Id,
                item.Name,
                item.TypeCode,
                item.CreatedOnUtc,
                item.ModifiedOnUtc))
            .ToArray();

        var totalPages = dataResult.TotalCount == 0
            ? 0
            : (int)Math.Ceiling(
                dataResult.TotalCount / (double)criteria.PageSize);

        return new RoutineSearchResult(
            items,
            criteria.PageNumber,
            criteria.PageSize,
            dataResult.TotalCount,
            totalPages);
    }

    /// <summary>
    /// Helper method to normalize whitespace in a string and enforce a maximum length.
    /// </summary>
    /// <param name="value">Optional routine search filter supplied by the caller.</param>
    /// <param name="maximumLength">Storage-compatible length limit after whitespace normalization.</param>
    /// <param name="parameterName">Filter name included in a validation failure.</param>
    /// <returns>null if the value is null or whitespace; otherwise, the normalized string.</returns>
    /// <exception cref="ArgumentException">The normalized filter exceeds its limit.</exception>
    private static string? NormalizeWhitespace(
        string? value,
        int maximumLength,
        string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = string.Join(
            ' ',
            value.Split(
                (char[]?)null,
                StringSplitOptions.RemoveEmptyEntries));

        if (normalized.Length > maximumLength)
        {
            throw new ArgumentException(
                $"The value cannot exceed {maximumLength} characters.",
                parameterName);
        }

        return normalized;
    }

    /// <inheritdoc/>
    public async Task<RoutineGetByIdModel?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        if (id < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(id),
                "The routine ID must be at least one.");
        }
        var dataResult = await _routineRepository.GetByIdAsync(id, cancellationToken);
        if (dataResult == null)
        {
            return null;
        }
        return new RoutineGetByIdModel(
            new RoutineSummary(
                dataResult.Routine.Id,
                dataResult.Routine.Name,
                dataResult.Routine.TypeCode,
                dataResult.Routine.CreatedOnUtc,
                dataResult.Routine.ModifiedOnUtc),
            dataResult.RoutineItems
                .Select(item => new RoutineItem(
                    item.RoutineItemId,
                    item.ParentRoutineId,
                    item.ContainerId,
                    item.ContainerName,
                    item.ReferencedRoutineId,
                    item.ReferencedRoutineName,
                    item.ReferencedRoutineTypeCode,
                    item.StepId,
                    item.StepText,
                    item.Position,
                    item.ReferencedRoutineCreatedOnUtc,
                    item.ReferencedRoutineModifiedOnUtc))
                .ToArray(),
            dataResult.ContainerItems
                .Select(item => new ContainerItem(
                    item.ContainerItemId,
                    item.ParentContainerId,
                    item.ContainerId,
                    item.ContainerName,
                    item.ReferencedRoutineId,
                    item.ReferencedRoutineName,
                    item.ReferencedRoutineTypeCode,
                    item.StepId,
                    item.StepText,
                    item.Position,
                    item.ReferencedRoutineCreatedOnUtc,
                    item.ReferencedRoutineModifiedOnUtc))
                .ToArray(),
            dataResult.GymItems
                .Select(item => new GymItem(
                    item.Id,
                    item.RoutineId,
                    item.Exercise,
                    item.Weight,
                    item.Sets,
                    item.RestAfterSets,
                    item.Position))
                .ToArray(), dataResult.Version);
    }
}
