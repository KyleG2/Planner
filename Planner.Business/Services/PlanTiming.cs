// Planner.Business/Services/PlanTiming.cs
// Pure timing-tree calculations used by plan editing and daily-plan projections. Offsets count
// minutes from midnight on the occurrence origin; expanded references are copies.

using Planner.Business.Models.Plans;

namespace Planner.Business.Services;

// All times are minutes from midnight on Day 1. References are expanded copies;
// shifting a placement never changes the routine that it refers to.
/// <summary>
/// Traverses expanded timing trees, shifts minute offsets and detects or repairs chronological
/// conflicts between siblings.
/// </summary>
public static class PlanTiming
{
    /// <summary>
    /// Enumerates a node and all descendants in display order, including expanded referenced content.
    /// </summary>
    public static IEnumerable<PlanNode> All(PlanNode node) => new[] { node }.Concat(node.Children.SelectMany(All));
    /// <summary>
    /// Returns the greatest explicit minute offset in a subtree, or minus one when the whole subtree
    /// is untimed.
    /// </summary>
    public static int End(PlanNode node) => All(node).Where(n => n.Start.HasValue).Select(n => n.Start!.Value).DefaultIfEmpty(-1).Max();
    /// <summary>
    /// Moves all explicit times in an expanded subtree by the same offset, preserving their relative
    /// spacing.
    /// </summary>
    public static void Shift(PlanNode node, int minutes)
    {
        foreach (var item in All(node)) if (item.Start.HasValue) item.Start += minutes;
    }
    /// <summary>
    /// Detects parent and sibling timing conflicts and optionally repairs them by shifting whole
    /// subtrees in display order.
    /// </summary>
    /// <param name="node">The expanded tree to inspect; alignment may populate a first-child anchor.</param>
    /// <param name="repair">Whether to shift conflicting subtrees forward, preserving their internal spacing.</param>
    /// <returns>
    /// True when no conflict was encountered. A repaired tree can still return false because a
    /// conflict existed during this pass; inspect it again to check the repaired result.
    /// </returns>
    public static bool Align(PlanNode node, bool repair)
    {
        var valid = true;
        if (node.Children.Count == 0) return true;
        // A timed parent anchors its first child. Repairs shift the child subtree as a unit so
        // nested spacing survives.
        if (node.Start.HasValue && node.Children.Any(n => All(n).Any(c => c.Start.HasValue)))
        {
            var first = node.Children[0];
            if (!first.Start.HasValue) first.Start = node.Start;
            if (first.Start != node.Start)
            {
                valid = false;
                if (repair) { var delta = node.Start.Value - (first.Start ?? node.Start.Value); Shift(first, delta); first.Start = node.Start; }
            }
        }
        var previous = node.Start.HasValue ? node.Start.Value - 1 : -1;
        foreach (var child in node.Children)
        {
            // Resolve a child's own boundaries first. Its final extent determines
            // the next sibling's earliest start, including nested references.
            if (!Align(child, repair)) valid = false;
            var earliest = All(child).Where(n => n.Start.HasValue).Select(n => n.Start!.Value).DefaultIfEmpty(-1).Min();
            if (earliest >= 0 && earliest <= previous)
            {
                valid = false; if (repair) Shift(child, previous + 1 - earliest);
            }
            previous = Math.Max(previous, End(child));
        }
        return valid;
    }
    /// <summary>Applies an occurrence clock to a copy, preserving the reusable root and relative child times.</summary>
    public static PlanNode ForOccurrence(PlanNode root, Planner.DataAccess.Contracts.Schedule.ScheduledRoutineData routine,
        Planner.DataAccess.Contracts.Schedule.RoutineDateData? selected, DateOnly date)
    {
        if (routine.ScheduleOptions is null && selected?.OverrideTime != true) return root;
        var settings = routine.ScheduleOptions is null ? null : System.Text.Json.JsonSerializer.Deserialize<AssignmentSchedule>(
            routine.ScheduleOptions,new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        var time = selected?.OverrideTime == true ? selected.Time : settings?.SameTimeEveryDay == false
            ? settings.Times.FirstOrDefault(t=>t.Weekday==((int)date.DayOfWeek+6)%7)?.Start : settings?.Time;
        var copy = System.Text.Json.JsonSerializer.Deserialize<PlanNode>(System.Text.Json.JsonSerializer.Serialize(root))!;
        int? start = time is null ? null : (root.Start ?? 0)/1440*1440+(int)EntryRules.ParseTime(time).ToTimeSpan().TotalMinutes;
        if (root.Start.HasValue && start.HasValue) Shift(copy,start.Value-root.Start.Value);
        copy.Start=start;
        return copy;
    }

    /// <summary>
    /// Converts a timing tree to actionable leaves with grouping paths, inherited anchors and
    /// immediate-follow hints.
    /// </summary>
    public static IReadOnlyList<PlanLeaf> Flatten(PlanNode root)
    {
        var result = new List<PlanLeaf>();
        // Carries parent anchors and group labels to leaves while excluding empty routine/container
        // nodes from daily actions.
        void Walk(PlanNode node, string path, string group, int? anchor = null, bool after = false, int? sourceRoutineId = null)
        {
            // A referenced routine changes the owner of its descendants. Keep this identity
            // separate from the full placement path used for daily completion.
            sourceRoutineId = node.RoutineId ?? sourceRoutineId;
            var time = node.Start ?? anchor;
            if (node.Children.Count == 0)
            {
                if (node.Type is not ("Container" or "Routine")) result.Add(new(path, node.Title, node.Type, time, after && !node.Start.HasValue, group, node.RoutineId, sourceRoutineId, node.Key));
                return;
            }
            // A timed group with otherwise untimed children is a quick sequence: the first leaf
            // takes the anchor and later leaves show an immediate-follow hint.
            var quick = time.HasValue && node.Children.All(c => !c.Start.HasValue);
            for (var i = 0; i < node.Children.Count; i++)
            {
                var child = node.Children[i];
                Walk(child, path + "/" + child.Key, string.IsNullOrEmpty(group) ? node.Title : group + " / " + node.Title,
                    quick ? i == 0 ? time : Math.Max(time!.Value, node.Children.Take(i).Select(End).DefaultIfEmpty(time.Value).Max()) : null, quick && (after || i > 0), sourceRoutineId);
            }
        }
        Walk(root, "root", ""); return result;
    }
}
