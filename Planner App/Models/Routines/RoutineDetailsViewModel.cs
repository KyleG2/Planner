// Planner App/Models/Routines/RoutineDetailsViewModel.cs
// MVC page/client shapes for routines. These projections carry display/request state across their
// layer boundary rather than representing database tables.

using Planner_App.Clients.Routines;

namespace Planner_App.Models.Routines;

/// <summary>
/// Combines routine API data and safe return navigation and builds the nested tree consumed by the
/// details partials.
/// </summary>
public sealed record RoutineDetailsViewModel(RoutineGetByIdApiResponse Data, string BackUrl)
{
    public bool IsGym => Data.Routine.TypeCode == "Gym";

    public IReadOnlyList<RoutineItemViewModel> Items
    {
        get
        {
            var children = Data.ContainerItems.ToLookup(item => item.ParentContainerId);
            // Builds one typed placement and recursively attaches owned container children,
            // preserving linked routines as cards.
            RoutineItemViewModel Map(int id, int? parent, int? container, string? name, int? reference,
                string? referenceName, string? type, int? step, string? text, int position,
                DateTime? created, DateTime? modified, int depth)
            {
                if (depth > 256) throw new InvalidDataException("The container hierarchy is too deep.");
                return new RoutineItemViewModel(id, parent, container is not null ? "Container" : step is not null ? "Step" : "Routine",
                    container ?? step ?? reference!.Value, name ?? text ?? referenceName!, position,
                    reference is null ? null : new RoutineCardViewModel(reference.Value, referenceName!, type!, created!.Value, modified)
                    { DetailsUrl = $"/Routines/Details/{reference}?returnUrl=%2FRoutines%2FDetails%2F{Data.Routine.Id}" },
                    container is null ? [] : children[container.Value].OrderBy(item => item.Position).Select(item =>
                        Map(item.Id, container, item.ContainerId, item.ContainerName, item.ReferencedRoutineId,
                            item.ReferencedRoutineName, item.ReferencedRoutineTypeCode, item.StepId, item.StepText,
                            item.Position, item.ReferencedRoutineCreatedOnUtc, item.ReferencedRoutineModifiedOnUtc, depth + 1)).ToArray());
            }
            return Data.RoutineItems.OrderBy(item => item.Position).Select(item => Map(item.Id, null,
                item.ContainerId, item.ContainerName, item.ReferencedRoutineId, item.ReferencedRoutineName,
                item.ReferencedRoutineTypeCode, item.StepId, item.StepText, item.Position,
                item.ReferencedRoutineCreatedOnUtc, item.ReferencedRoutineModifiedOnUtc, 0)).ToArray();
        }
    }
}

/// <summary>
/// Ordered placement displayed as a step, owned container or linked routine, including recursively
/// mapped children.
/// </summary>
public sealed record RoutineItemViewModel(int Id, int? ParentContainerId, string Kind, int ContentId,
    string Text, int Position, RoutineCardViewModel? Reference, IReadOnlyList<RoutineItemViewModel> Children);
