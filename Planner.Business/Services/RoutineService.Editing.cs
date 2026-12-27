// Planner.Business/Services/RoutineService.Editing.cs
// Routine creation and editor validation, paired with RoutineService.cs. The editor repository and
// Planning.ApplyRoutineEdit enforce the atomic SQL graph mutation.

using Planner.Business.Models.Routines;
using Planner.DataAccess.Contracts.Routines;

namespace Planner.Business.Services;

/// <summary>
/// Validates routine editor commands before the SQL transaction enforces ownership, graph integrity
/// and concurrency.
/// </summary>
public sealed partial class RoutineService
{
    /// <summary>
    /// Normalizes the routine name, restricts the fixed routine kind and creates the library
    /// definition.
    /// </summary>
    public Task<int> CreateAsync(string name, string typeCode, CancellationToken cancellationToken = default)
    {
        name = RequireText(name, 150);
        if (typeCode is not ("Regular" or "Gym"))
            throw new ArgumentException("Choose a regular or gym routine.");
        return _routineRepository.CreateAsync(name, typeCode, cancellationToken);
    }

    /// <summary>
    /// Validates the editor command and rowversion, preventing ordinary reorders from creating timing
    /// conflicts before SQL applies it.
    /// </summary>
    public async Task ApplyEditAsync(int id, RoutineEdit edit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        if (id < 1 || edit.ParentContainerId is < 1 || edit.ItemId is < 1 || edit.SourceId is < 1)
            throw new ArgumentException("The routine, parent and item IDs must be positive.");
        if (edit.Action is not ("Add" or "Paste" or "RenameRoutine" or "RenameItem" or "UpdateExercise" or "Reorder" or "Remove" or "DeleteRoutine"))
            throw new ArgumentException("Unknown edit action.");
        byte[] version;
        try { version = Convert.FromBase64String(edit.ExpectedVersion ?? ""); }
        catch (FormatException) { throw new ArgumentException("Reload the routine before editing."); }
        if (version.Length != 8) throw new ArgumentException("Reload the routine before editing.");

        // Editor item IDs identify placements. Source IDs identify content to reference or copy, and
        // insertion positions are one-based sibling ordinals.
        if (edit.Action is "Add" or "Paste")
        {
            if (edit.Kind is not ("Step" or "Container" or "Routine" or "Exercise"))
                throw new ArgumentException("Choose an item type.");
            if (edit.Position is null or < 1) throw new ArgumentException("Choose an insertion position.");
            if ((edit.Action == "Paste" || edit.Kind == "Routine") && edit.SourceId is null)
                throw new ArgumentException("Choose an item to reference or copy.");
        }
        if ((edit.Action is "RenameItem" or "UpdateExercise" or "Remove") && edit.ItemId is null)
            throw new ArgumentException("Choose an item to edit.");

        var value = edit.Value;
        if (edit.Action is "RenameRoutine" or "RenameItem" or "UpdateExercise" ||
            (edit.Action == "Add" && edit.Kind != "Routine"))
        {
            value = RequireText(value, edit.Action == "RenameItem" || edit.Kind is "Step" or "Container" ? 75 : 150);
        }
        if (edit.Action == "UpdateExercise" || (edit.Action == "Add" && edit.Kind == "Exercise"))
        {
            if (edit.Weight is null or < 0 or > 999999.99m || decimal.Round(edit.Weight.Value, 2) != edit.Weight)
                throw new ArgumentException("Weight must be between 0 and 999999.99 with at most two decimal places.");
            if (edit.Sets is null or < 1 || edit.RestAfterSets is null or < 0)
                throw new ArgumentException("Sets must be positive and rest must be zero or more seconds.");
        }
        var order = edit.Order ?? [];
        if (order.Any(itemId => itemId < 1) || order.Distinct().Count() != order.Length)
            throw new ArgumentException("Include each item exactly once in the order.");

        // Ordinary editor reorders cannot silently move timed siblings into overlap. Redirect such
        // changes through Times & order, which previews the shifts.
        if (edit.Action == "Reorder" && _planTrees is not null)
        {
            var data = await _routineRepository.GetByIdAsync(id, cancellationToken);
            if (data?.Routine.TypeCode == "Regular")
            {
                var tree = await _planTrees.GetAsync("R", id, cancellationToken);
                var key = edit.ParentContainerId is null ? "root" :
                    data.RoutineItems.FirstOrDefault(i => i.ContainerId == edit.ParentContainerId) is { } top ? "r" + top.RoutineItemId :
                    data.ContainerItems.FirstOrDefault(i => i.ContainerId == edit.ParentContainerId) is { } nested ? "c" + nested.ContainerItemId : "";
                var parent = PlanTiming.All(tree.Root).FirstOrDefault(n => n.Key == key && !n.ReadOnly);
                if (parent is not null && order.Length == parent.Children.Count && parent.Children.All(n => order.Contains(int.Parse(n.Key[1..]))))
                {
                    parent.Children = order.Select(itemId => parent.Children.Single(n => int.Parse(n.Key[1..]) == itemId)).ToList();
                    if (!PlanTiming.Align(tree.Root, false, out var conflict))
                        throw new ArgumentException($"{conflict} Use Times & order to adjust the move.");
                }
            }
        }

        // SQL rechecks the rowversion, ownership and graph invariants under the shared mutation
        // lock; this validation is not a replacement for the transaction.
        await _editorRepository.ApplyAsync(id, new RoutineEditData(edit.Action, version,
            edit.ParentContainerId, edit.ItemId, edit.Kind, value, edit.Position, edit.SourceId,
            order, edit.Weight, edit.Sets, edit.RestAfterSets), cancellationToken);
    }

    /// <summary>
    /// Trims required editor text and enforces the target content's character limit.
    /// </summary>
    private static string RequireText(string? text, int maximumLength)
    {
        text = text?.Trim();
        if (string.IsNullOrWhiteSpace(text) || text.Length > maximumLength)
            throw new ArgumentException($"Enter between 1 and {maximumLength} characters.");
        return text;
    }
}
