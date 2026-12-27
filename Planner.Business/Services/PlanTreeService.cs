// Planner.Business/Services/PlanTreeService.cs
// Builds the editable Times & order tree from DAL snapshots. Referenced routines expand as read-only
// copies, while confirmed timing/order edits persist through PlanRepository.

using Planner.Business.Models.Plans;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Plans;
using Planner.DataAccess.Contracts.Entries;
using Planner.DataAccess.Repositories;
using Planner.DataAccess.Exceptions;

namespace Planner.Business.Services;

/// <summary>
/// Builds timing trees from routine placements or checklist items and saves validated timing and
/// sibling-order changes.
/// </summary>
public sealed class PlanTreeService(IPlanRepository plans, IRoutineRepository routines, IPlannerEntryRepository entries)
{
    /// <summary>
    /// Builds an expanded routine or checklist timing tree using stored minute offsets and both
    /// concurrency versions.
    /// </summary>
    /// <param name="kind">R for a saved routine, or E for a planner-entry checklist.</param>
    /// <param name="id">The source ID within the selected kind and authenticated owner.</param>
    /// <param name="token">Cancels repository reads while expanding the tree.</param>
    /// <param name="state">An existing request snapshot, or null to load timing and completion state.</param>
    /// <returns>An expanded tree and the definition/timing versions required for subsequent edits.</returns>
    public async Task<TimingView> GetAsync(string kind, int id, CancellationToken token, PlanStateData? state = null)
    {
        if (kind is not ("R" or "E") || id < 1) throw new ArgumentException("Choose a routine or to-do list.");
        state ??= await plans.GetAsync(token);
        var timing = state.Timings.Find(t => t.Kind == kind && t.Id == id);
        var times = timing?.Times ?? [];
        if (kind == "E")
        {
            var entry = (await entries.GetAsync(id, token)).Entries.Single();
            if (entry.Type is not ("O" or "R" or "P")) throw new ArgumentException("Only lists have item times.");
            var root = EntryTree(entry, times);
            return new(kind, id, entry.Version, timing?.Version, root);
        }
        var count = 0;
        // Expands a referenced routine with a separate ancestor set to detect cycles without
        // rejecting legitimate sibling reuse.
        async Task<(PlanNode Root, string Version)> Routine(int routineId, HashSet<int> ancestors, int treeDepth = 0)
        {
            // Bound depth and total expanded placements as well as cycles, because valid-looking
            // references can otherwise produce an impractically large tree.
            if (treeDepth >= 32 || ancestors.Count >= 32 || !ancestors.Add(routineId)) throw new ArgumentException("This routine contains a circular or overly deep reference.");
            var data = await routines.GetByIdAsync(routineId, token) ?? throw new ArgumentException("This routine no longer exists.");
            var sourceTiming=state.Timings.Find(t => t.Kind == "R" && t.Id == routineId);
            var map = sourceTiming?.Times ?? [];
            var root = new PlanNode { Title = data.Routine.Name, Type = data.Routine.TypeCode == "Gym" ? "Workout" : "Routine", RoutineId = routineId,
                SourceVersion=data.Version,TimingVersion=sourceTiming?.Version,Start = map.TryGetValue("root", out var start) ? start : null };
            // Builds one placement, recursively expanding owned containers and read-only copies of
            // referenced routine children.
            async Task<PlanNode> Item(string key, int? containerId, string? containerName, int? referenceId, string? step, int depth = 0)
            {
                if (depth >= 32) throw new ArgumentException("This routine has too many nested containers. Split it into smaller routines.");
                if (++count > 2000) throw new ArgumentException("This plan is too large to expand. Split it into smaller routines.");
                var node = new PlanNode { Key = key, Title = containerName ?? step ?? "Routine", Type = containerId.HasValue ? "Container" : referenceId.HasValue ? "Routine" : "Step", Start = map.TryGetValue(key, out var minute) ? minute : null };
                if (containerId.HasValue)
                    foreach (var child in data.ContainerItems.Where(c => c.ParentContainerId == containerId).OrderBy(c => c.Position))
                        node.Children.Add(await Item("c" + child.ContainerItemId, child.ContainerId, child.ContainerName, child.ReferencedRoutineId, child.StepText, depth + 1));
                if (referenceId.HasValue)
                {
                    var linked = (await Routine(referenceId.Value, new(ancestors), depth + 1)).Root;
                    // A reference placement may shift this expanded copy. Its source routine timing
                    // map remains untouched.
                    var offset = node.Start.HasValue ? node.Start.Value - (PlanTiming.Anchor(linked) ?? 0) : 0;
                    PlanTiming.Shift(linked, offset);
                    node.Title = linked.Title; node.Type = linked.Type; node.RoutineId = referenceId;
                    node.SourceVersion=linked.SourceVersion;node.TimingVersion=linked.TimingVersion;
                    node.Start ??= linked.Start; node.Children = linked.Children;
                    foreach (var child in node.Children.SelectMany(PlanTiming.All)) child.ReadOnly = true;
                }
                return node;
            }
            if (root.Type != "Workout")
                foreach (var item in data.RoutineItems.OrderBy(i => i.Position))
                    root.Children.Add(await Item("r" + item.RoutineItemId, item.ContainerId, item.ContainerName, item.ReferencedRoutineId, item.StepText, treeDepth));
            return (root, data.Version);
        }
        var result = await Routine(id, []);
        // A read must not turn an untimed step into a saved placement.
        return new(kind, id, result.Version, timing?.Version, result.Root);
    }
    /// <summary>
    /// Builds checklist leaves and shifts their stored offsets to the shared or selected occurrence's
    /// start time.
    /// </summary>
    public static PlanNode EntryTree(PlannerEntryData entry, Dictionary<string, int> times, string? occurrenceTime = null)
    {
        var baseStart = times.TryGetValue("root", out var minute) ? (int?)minute : null;
        var time = occurrenceTime ?? (entry.SameTimeEveryDay ? entry.Time : null);
        var actualStart = time is not null ? EntryRules.ParseTime(time).Hour * 60 + EntryRules.ParseTime(time).Minute : entry.SameTimeEveryDay ? null : baseStart;
        var root = new PlanNode { Title = entry.Title, Type = entry.Type == "P" ? "Permanent list" : "List", Start = baseStart };
        root.Children = entry.Items.OrderBy(i => i.Position).Select(i => new PlanNode
        {
            Key = "i" + i.Id.ToString("D"), Title = i.Text, Type = "To-do", Start = times.TryGetValue("i" + i.Id.ToString("D"), out var m) ? m : null
        }).ToList();
        if (baseStart.HasValue && actualStart.HasValue) PlanTiming.Shift(root, actualStart.Value - baseStart.Value);
        root.Start = actualStart;
        PlanTiming.Align(root, false);
        return root;
    }
    /// <summary>
    /// Restores the latest completed reusable-list definition when its preserved snapshot applies to
    /// the requested origin.
    /// </summary>
    public static PlannerEntryData? FrozenEntry(PlannerEntryData entry, DateOnly? origin = null)
    {
        if (entry.Type != "R" || entry.CompletedSnapshot is null || origin.HasValue && origin != entry.CompletedThroughDate) return null;
        var frozen = System.Text.Json.JsonSerializer.Deserialize<PlannerEntryData>(entry.CompletedSnapshot);
        if (frozen is not null) frozen.Type = entry.Type;
        return frozen;
    }
    /// <summary>
    /// Chooses the saved shared or weekday-specific start for a list's origin date.
    /// </summary>
    public static string? OccurrenceTime(PlannerEntryData entry, DateOnly origin) => entry.Dates.FirstOrDefault(d=>d.Date==origin && d.OverrideTime) is {} selected ? selected.Time : entry.SameTimeEveryDay ? entry.Time
        : entry.Times.FirstOrDefault(t => t.Weekday == ((int)origin.DayOfWeek + 6) % 7)?.Start;
    /// <summary>
    /// Bounds the lookback needed for multi-day lists, allowing up to thirty following days and
    /// untimed-root carryover.
    /// </summary>
    public static int Span(PlanNode root) => Math.Min(30, Math.Max(0, (PlanTiming.End(root) + (root.Start is null ? 1439 : 0)) / 1440));
    /// <summary>
    /// Validates versions and owned nodes, previews timing conflicts and saves confirmed minute
    /// offsets and sibling orders together.
    /// </summary>
    public async Task<TimingResult> EditAsync(string kind, int id, TimingEdit edit, CancellationToken token)
    {
        var view = await GetAsync(kind, id, token);
        PlannerEntryData? entryDefinition = null;
        if (kind == "E")
        {
            entryDefinition = (await entries.GetAsync(id, token)).Entries.Single();
            if (entryDefinition.Type == "O" && entryDefinition.CompletedAtUtc.HasValue) throw new ArgumentException("This completed list is locked.");
            if (entryDefinition.Type == "P" && edit.Action == "SetTime") throw new ArgumentException("Permanent lists have an order, but no scheduled times.");
            if (edit.Key == "root" && edit.Minutes >= 1440) throw new ArgumentException("The list starts on its scheduled date. Choose Day 1 for its start; individual to-dos can continue on later days.");
        }
        if (view.SourceVersion != edit.SourceVersion || view.Version != edit.Version) throw new PlannerDataException(PlannerDataError.StaleState, 51601, "This plan has changed. Reload before editing its times or order.");
        if (edit.Minutes is < 0 or >= 44640 || edit.Action is not ("SetTime" or "Move")) throw new ArgumentException("Choose a time between Day 1 and Day 31.");
        var node = PlanTiming.All(view.Root).FirstOrDefault(n => n.Key == edit.Key && !n.ReadOnly) ?? throw new ArgumentException("Choose an item in this plan.");
        var parent = PlanTiming.All(view.Root).FirstOrDefault(n => n.Children.Contains(node));
        if (edit.Action == "Move")
        {
            if (parent is null || parent.Key != edit.Parent || edit.Index is null || edit.Index < 0 || edit.Index >= parent.Children.Count) throw new ArgumentException("Items can move only within their current parent.");
            parent.Children.Remove(node); parent.Children.Insert(edit.Index.Value, node);
        }
        if (edit.Action == "SetTime" || edit.Minutes.HasValue)
        {
            if (edit.Minutes.HasValue) PlanTiming.Shift(node, edit.Minutes.Value - (node.Start ?? PlanTiming.All(node).Where(n => n.Start.HasValue).Select(n => n.Start!.Value).DefaultIfEmpty(0).Min()));
            node.Start = edit.Minutes;
            if (edit.Action == "SetTime" && parent is not null && node.Start.HasValue)
            {
                // Untimed items keep their slots; sort the timed slots chronologically.
                var sorted = parent.Children.Where(n => n.Start.HasValue).OrderBy(n => n.Start).ToQueue();
                for (var i = 0; i < parent.Children.Count; i++) if (parent.Children[i].Start.HasValue) parent.Children[i] = sorted.Dequeue();
            }
        }
        // First detect conflicts without moving anything. The caller sees either a new-time request
        // or a repaired preview and must confirm shifts before they are saved.
        var valid = PlanTiming.Align(view.Root, false, out var conflict);
        if (!valid && edit.Action == "Move" && !edit.Minutes.HasValue)
            return new(false, true, false, $"{conflict} Choose a new start time for the moved item. Its children will keep their spacing.", view);
        if (!valid && !edit.ConfirmShifts)
        {
            PlanTiming.Align(view.Root, true);
            return new(false, false, true, $"{conflict} Shift the conflicting items to follow in order? The preview shows their proposed times.", view);
        }
        if (!valid) PlanTiming.Align(view.Root, true);
        if (PlanTiming.All(view.Root).Any(n => n.Start is < 0 or >= 44640)) throw new ArgumentException("The shifted plan must fit within 31 days.");
        if (entryDefinition is { SameTimeEveryDay: false } && entryDefinition.Times.Count > 0)
        {
            var starts = entryDefinition.Times.Select(t => EntryRules.ParseTime(t.Start)).Select(t => t.Hour * 60 + t.Minute);
            if (starts.Max() - (view.Root.Start ?? 0) + PlanTiming.End(view.Root) >= 44640)
                throw new ArgumentException("The list must fit within 31 days on every weekday. Move its final items earlier.");
        }
        // Persist only this source's editable nodes. Expanded reference descendants are display
        // copies owned by their separate routines.
        var owned = PlanTiming.All(view.Root).Where(n => !n.ReadOnly).ToArray();
        var times = owned.Where(n => n.Start.HasValue).ToDictionary(n => n.Key, n => n.Start!.Value);
        var orders = owned.Where(n => n.Children.Count > 0 && n.Children.All(c => !c.ReadOnly))
            .Select(n => new PlanOrderData(n.Key, n.Children.Select(c => c.Key).ToArray())).ToArray();
        await plans.SaveAsync(new() { Kind = kind, Id = id, Version = view.Version, Times = times }, view.SourceVersion, orders, token);
        return new(true, false, false, null, await GetAsync(kind, id, token));
    }
}

/// <summary>
/// Supplies ordered queue consumption when timed sibling slots are reassigned during plan editing.
/// </summary>
internal static class PlanQueueExtension
{
    /// <summary>
    /// Materializes a stable FIFO sequence for refilling the existing timed sibling slots after
    /// chronological sorting.
    /// </summary>
    public static Queue<T> ToQueue<T>(this IEnumerable<T> values) => new(values);
}
