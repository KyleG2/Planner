using Planner.Business.Models.Plans;
using Planner.Business.Services;

namespace Planner.Api.Infrastructure;

public sealed record Placement(string Path, string Title, string[] Parents, int? Minute, bool After, bool Done, int AfterDay = 0);
public sealed record ReminderPlan(string Kind, int Id, DateOnly Origin, string Title, int? Start,
    bool Scheduled, bool HasItems, bool Completed, Placement[] Items, bool AllDay = false, bool Permanent = false);
public sealed record Notice(DateTime Slot, DateOnly Target, string? Key, string Title, string Body, int Count);

public static class ReminderSchedule
{
    private static readonly TimeZoneInfo London = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

    // One-day exceptions take priority over effective-dated settings and the original default.
    public static Reminder? Resolve(IEnumerable<Reminder> rules, DateOnly date) =>
        rules.Where(r => r.Date == null || r.Date == date || r.Future && r.Date <= date)
            .OrderByDescending(r => r.Date.HasValue && !r.Future).ThenByDescending(r => r.Date).FirstOrDefault();

    public static bool SamePlan(Reminder a, Reminder b) => a.Owner == b.Owner && a.Kind == b.Kind && a.Id == b.Id;

    public static void Save(List<Reminder> rules, Reminder change, bool inherit)
    {
        rules.RemoveAll(r => SamePlan(r,change) && (change.Future
            ? r.Future && (inherit ? r.Date == change.Date : r.Date >= change.Date)
            : change.Date == null ? r.Date == null || r.Future : r.Date == change.Date && !r.Future));
        if (!inherit && (!change.Off || change.Date.HasValue)) rules.Add(change);
    }

    public static string? Validate(Reminder rule, ReminderPlan plan)
    {
        static bool Valid(TimeOnly? time, int? before) => time.HasValue
            ? before == null && time.Value.Ticks % TimeSpan.TicksPerMinute == 0
            : before is >= 0 and <= 1439;
        if (rule.Mode is not ("whole" or "timed" or "selected") || !plan.HasItems && rule.Mode != "whole")
            return "Choose a reminder mode available for this plan.";
        if (rule.Mode == "whole" && !Valid(rule.Time,rule.Before) ||
            rule.Mode == "timed" && (rule.Time != null || !Valid(null,rule.Before)))
            return "Choose a clock time or an advance of up to 1,439 minutes.";
        if (rule.Mode == "whole" && rule.Before.HasValue && plan.Start == null)
            return "Set a plan start or choose a specific reminder time.";
        if (rule.Mode == "selected" && (rule.Before != null || rule.Time != null))
            return "Choose times on the selected items.";
        if (rule.Mode != "selected") return rule.Items is {Length: > 0} ? "Only selected mode accepts items." : null;
        if (rule.Items is not {Length: > 0 and <= 2000}) return "Choose at least one item.";
        var items = plan.Items.ToDictionary(i => i.Path);
        var seen = new HashSet<string>();
        foreach (var choice in rule.Items)
        {
            if (choice?.Path == null || !seen.Add(choice.Path) || !items.TryGetValue(choice.Path,out var item))
                return "The plan has changed. Reopen Edit schedule and check your choices.";
            if (!Valid(choice.Time,choice.Before) || choice.Before.HasValue && item.Minute == null)
                return "Choose a specific clock time for items without a scheduled time.";
        }
        return null;
    }

    public static Placement[] Placements(PlanNode root, Func<string, bool> done)
    {
        var parents = new Dictionary<string,string[]>();
        void Visit(PlanNode node, string path, string[] names)
        {
            parents[path] = names;
            foreach (var child in node.Children)
                Visit(child,path+"/"+child.Key,node == root ? [] : [..names,node.Title]);
        }
        Visit(root,"root",[]);
        return PlanTiming.Flatten(root).Where(l => l.Path != "root").Select(l =>
            new Placement(l.Path,l.Title,parents[l.Path],l.ImmediatelyAfter ? null : l.Minutes,l.ImmediatelyAfter,done(l.Path),
                l.ImmediatelyAfter ? (l.Minutes ?? 0)/1440 : 0)).ToArray();
    }

    // A gap in spring moves to the first valid minute. Repeated autumn times fire once.
    public static DateTime WallClock(DateTime local)
    {
        while (London.IsInvalidTime(local)) local = local.AddMinutes(1);
        return local;
    }

    public static DateTimeOffset Instant(DateTime local)
    {
        local = WallClock(local);
        var offset = London.IsAmbiguousTime(local) ? London.GetAmbiguousTimeOffsets(local).Max() : London.GetUtcOffset(local);
        return new DateTimeOffset(local,offset);
    }

    public static Notice[] Expand(ReminderPlan plan, Reminder rule)
    {
        if (!plan.Scheduled || plan.Completed || rule.Off) return [];
        var alarms = new List<(DateTime Slot, Placement? Item)>();
        var midnight = plan.Origin.ToDateTime(TimeOnly.MinValue);
        void Add(Placement? item, TimeOnly? time, int? before)
        {
            var minute = item == null ? plan.Start : item.Minute;
            if (time == null && (minute == null || before == null)) return;
            var slot = time.HasValue ? midnight.AddDays(minute/1440 ?? item?.AfterDay ?? 0).Add(time.Value.ToTimeSpan())
                : midnight.AddMinutes(minute!.Value - before!.Value);
            alarms.Add((WallClock(slot),item));
        }
        if (rule.Mode == "whole") Add(null,rule.Time,rule.Before);
        else
        {
            if (rule.IncludeStart) Add(null,null,0);
            var choices = rule.Items?.ToDictionary(i=>i.Path);
            foreach (var item in plan.Items.Where(i=>!i.Done))
            {
                if (rule.Mode == "timed") Add(item,null,rule.Before);
                else if (choices != null && choices.TryGetValue(item.Path,out var option)) Add(item,option.Time,option.Before);
            }
        }
        return alarms.GroupBy(a=>a.Slot).OrderBy(g=>g.Key).Select(group=>{
            var items = group.Where(a=>a.Item != null).Select(a=>a.Item!).ToArray();
            var first = items.FirstOrDefault();
            var minute = first == null ? plan.Start : first.Minute;
            var target = plan.Origin.AddDays(minute/1440 ?? first?.AfterDay ?? 0);
            var when = minute.HasValue ? $"Scheduled for {midnight.AddMinutes(minute.Value):HH:mm} (UK time)" :
                plan.AllDay ? "All day" : "Day Plan";
            if (target != DateOnly.FromDateTime(group.Key)) when += $" · {target:d MMM}";
            var title = first?.Title ?? plan.Title;
            var body = first == null ? when : string.Join(" → ",new[]{plan.Title}.Concat(first.Parents))+" · "+when;
            if (items.Length > 1)
            {
                title = $"{items.Length} items · {plan.Title}";
                body = string.Join(", ",items.Take(3).Select(i=>i.Title)) + (items.Length>3 ? $" +{items.Length-3} more" : "");
            }
            if (first != null && group.Any(a=>a.Item == null)) body = "Plan starts · "+body;
            var path = plan.Permanent ? "permanent" : first?.Path ??
                plan.Items.FirstOrDefault(i=>!i.Done && (i.Minute/1440 ?? i.AfterDay)==target.DayNumber-plan.Origin.DayNumber)?.Path ?? "root";
            var key = $"{plan.Kind}:{plan.Id}:{plan.Origin:yyyy-MM-dd}:{path}";
            return new Notice(group.Key,plan.Permanent ? plan.Origin : target,key,title,body,items.Length);
        }).ToArray();
    }
}
