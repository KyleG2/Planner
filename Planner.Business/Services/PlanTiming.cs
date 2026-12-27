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
    public static bool Align(PlanNode node, bool repair) => Align(node, repair, out _);

    /// <summary>Aligns the tree and describes the first conflict in terms of the items and times involved.</summary>
    public static bool Align(PlanNode node, bool repair, out string? conflict, bool preserveUntimed=false)
    {
        conflict = null;
        if (node.Children.Count == 0) return true;
        // An untimed first child inherits its parent's time in a mixed timing tree.
        // Explicit times can start later. Repair moves an early first subtree as a unit.
        if (!preserveUntimed && node.Start.HasValue && node.Children.Any(n => All(n).Any(c => c.Start.HasValue)))
        {
            var first = node.Children[0];
            first.Start ??= node.Start;
            if (first.Start is int firstStart && firstStart < node.Start.Value)
            {
                conflict = EarlierThan(first, node);
                if (repair) Shift(first, node.Start.Value - firstStart);
            }
        }
        PlanNode? previous = node.Start.HasValue ? node : null;
        foreach (var child in node.Children)
        {
            // Resolve a child's own boundaries first. Its final extent determines
            // the next sibling's earliest start, including nested references.
            Align(child, repair, out var childConflict,preserveUntimed);
            conflict ??= childConflict;
            PlanNode? earliest = null;
            PlanNode? latest = null;
            foreach (var item in All(child))
            {
                if (item.Start is not int minute) continue;
                if (earliest is null || minute < earliest.Start) earliest = item;
                if (latest is null || minute >= latest.Start) latest = item;
            }
            if (earliest?.Start is int start && start >= 0 && previous?.Start is int previousStart && start < previousStart)
            {
                conflict ??= EarlierThan(earliest, previous);
                if (repair) Shift(child, previousStart - start);
            }
            if (latest?.Start is int end && (previous is null || end >= previous.Start))
                previous = latest;
        }
        return conflict is null;
    }

    private static string EarlierThan(PlanNode item, PlanNode previous) =>
        $"“{item.Title}” ({Clock(item.Start!.Value)}) is scheduled before “{previous.Title}” ({Clock(previous.Start!.Value)}), which appears earlier in the plan.";

    private static string Clock(int minutes)
    {
        var time = TimeOnly.FromTimeSpan(TimeSpan.FromMinutes((minutes % 1440 + 1440) % 1440)).ToString("HH:mm");
        return minutes >= 1440 ? $"Day {minutes / 1440 + 1}, {time}" : time;
    }
    // Inferred anchors never become explicit times on the reusable definition.
    public static int? Anchor(PlanNode node) => All(node).FirstOrDefault(n=>n.Start.HasValue)?.Start;

    // Clock changes can carry a routine past midnight. Nested adjustments add
    // together along each branch, but unrelated siblings do not extend one another.
    public static int Lookback(PlanNode root,string? options)
    {
        var settings=options==null?null:System.Text.Json.JsonSerializer.Deserialize<AssignmentSchedule>(
            options,new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        var maximum=settings?.ContainerShifts.GroupBy(x=>x.Key).ToDictionary(g=>g.Key,g=>Math.Max(0,g.Max(x=>x.Minutes)));
        int Extra(PlanNode n) => (n.Type=="Container"&&!n.ReadOnly ? maximum?.GetValueOrDefault(n.Key)??0 : 0)
            + n.Children.Select(Extra).DefaultIfEmpty().Max();
        return Math.Min(30,1+Math.Max(0,End(root)+(maximum?.Count>0?Extra(root):0))/1440);
    }

    public static PlanNode ForOccurrence(PlanNode root, Planner.DataAccess.Contracts.Schedule.ScheduledRoutineData routine,
        Planner.DataAccess.Contracts.Schedule.RoutineDateData? selected, DateOnly date)
    {
        var settings = routine.ScheduleOptions is null ? null : System.Text.Json.JsonSerializer.Deserialize<AssignmentSchedule>(
            routine.ScheduleOptions,new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        var time = selected?.OverrideTime == true ? selected.Time : settings?.SameTimeEveryDay == false
            ? settings.Times.FirstOrDefault(t=>t.Weekday==((int)date.DayOfWeek+6)%7)?.Start : settings?.ClockOn(date);
        return Place(root,settings,time,date);
    }

    public static void ValidateSchedule(PlanNode root,AssignmentSchedule schedule,DateOnly today)
    {
        var first=schedule.OnlyOccurrence??schedule.EffectiveFrom??today;
        var days=schedule.ContainerShifts.Select(x=>x.From).Concat(schedule.Dates.Where(d=>d.IsIncluded).Select(d=>d.Date))
            .Append(first).Where(d=>d>=first && (schedule.OnlyOccurrence==null || d==first)).Distinct();
        var seen=new HashSet<string>();
        foreach(var day in days) {
            var exact=schedule.Dates.FirstOrDefault(x=>x.Date==day && x.OverrideTime);
            var clocks=exact!=null ? new[]{exact.Time} : schedule.SameTimeEveryDay ? new[]{schedule.Time,schedule.Progression?.Limit??schedule.Time}.Distinct().ToArray() :
                schedule.Times.Select(t=>t.Start).Append(null).Distinct().ToArray();
            var active=string.Join(",",schedule.ContainerShifts.Where(x=>x.Single?x.From==day:x.From<=day)
                .Select(x=>x.From.DayNumber*2+(x.Single?1:0)));
            foreach(var time in clocks)
                if(seen.Add(active+"|"+time)) Place(root,schedule,time,day,true);
        }
    }

    public static PlanNode Place(PlanNode root,AssignmentSchedule? settings,string? time,DateOnly date,bool validate=false)
    {
        var anchor=Anchor(root);
        var shifts=settings?.ContainerShifts.Where(x=>x.Single ? x.From==date : x.From<=date)
            .GroupBy(x=>x.Key).ToDictionary(g=>g.Key,g=>g.OrderByDescending(x=>x.Single).ThenByDescending(x=>x.From).First().Minutes);
        if(time is null && anchor==root.Start && !(shifts?.Count>0)) return root;
        var copy=System.Text.Json.JsonSerializer.Deserialize<PlanNode>(System.Text.Json.JsonSerializer.Serialize(root))!;
        if(time is not null) {
            var start=(anchor??0)/1440*1440+(int)EntryRules.ParseTime(time).ToTimeSpan().TotalMinutes;
            if(anchor.HasValue) Shift(copy,start-anchor.Value);
            copy.Start=start;
        }
        if(shifts?.Count>0) {
            foreach(var node in All(copy).Where(n=>!n.ReadOnly && n.Type=="Container"))
                if(shifts.TryGetValue(node.Key,out var minutes)) Shift(node,minutes);
            // An outdated adjustment must never make a changed definition unreadable.
            if(!Align(copy,false,out var conflict,true) || All(copy).Any(n=>n.Start is <0 or >=44640)) {
                if(validate) throw new ArgumentException(conflict ?? "Keep all adjusted items within days 1–31.");
                return Place(root,null,time,date);
            }
        }
        if(validate && End(copy)>=44640) throw new ArgumentException("Keep all adjusted items within days 1–31.");
        copy.Start ??= Anchor(copy);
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
            var quick = time.HasValue && node.Children.All(c => Anchor(c) is null);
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
