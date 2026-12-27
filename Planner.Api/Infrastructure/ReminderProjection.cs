using Planner.Business.Services;
using Planner.Business.Models.Plans;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Entries;
using Planner.DataAccess.Contracts.Plans;
using Planner.DataAccess.Contracts.Schedule;

namespace Planner.Api.Infrastructure;

// Scoped to one authenticated account or one worker pass. Read each source once,
// then expand just the relevant origins, including the preceding days of long plans.
public sealed class ReminderProjection(IPlanRepository plans, IScheduleRepository schedule,
    IPlannerEntryRepository entries, PlanTreeService trees, TimeProvider clock)
{
    private PlanStateData? state;
    private PlannerEntrySnapshot? snapshot;
    private readonly List<(DateOnly Start, DateOnly End, ScheduleData Calendar)> calendars = [];

    private async Task<ScheduleData> Calendar(DateOnly start, DateOnly end, CancellationToken token)
    {
        var cached = calendars.FirstOrDefault(c => c.Start <= start && c.End >= end);
        if (cached.Calendar != null) return cached.Calendar;
        var data = await schedule.GetAsync(start,end,token);
        calendars.Add((start,end,data));
        return data;
    }

    public async Task<List<ReminderPlan>> Load(string kind,int id,DateOnly start,DateOnly end,
        bool editor,CancellationToken token)
    {
        state ??= await plans.GetAsync(token);
        var result = new List<ReminderPlan>();
        if (kind == "R")
        {
            PlanNode? root = null;
            // The calendar repository accepts at most 74 dates per request.
            for (var from=start; from<=end; from=from.AddDays(74))
            {
                var to=from.AddDays(Math.Min(73,end.DayNumber-from.DayNumber));
                var data=await Calendar(from,to,token);
                var routine=data.Routines.FirstOrDefault(r => r.Id==id);
                if (routine == null) break;
                root ??= (await trees.GetAsync(kind,id,token,state)).Root;
                var span = PlanTiming.Lookback(root,routine.ScheduleOptions);
                for (var day=from; day<=to; day=day.AddDays(1))
                {
                    if (!editor && day < end.AddDays(-span-2)) continue;
                    var occurrence=Routine(state,data,routine,root,day);
                    if (occurrence==null) continue;
                    result.Add(occurrence);
                    if (editor) return result;
                }
            }
            if (editor && result.Count==0)
            {
                root ??= (await trees.GetAsync(kind,id,token,state)).Root;
                result.Add(new(kind,id,start,root.Title,PlanTiming.Anchor(root),false,root.Type!="Workout",false,
                    ReminderSchedule.Placements(root,_=>false)));
            }
            return result;
        }

        snapshot ??= await entries.GetAsync(null,token);
        return Entries(state,snapshot,id,start,end,editor,clock.GetUtcNow());
    }

    public static ReminderPlan? Routine(PlanStateData state,ScheduleData data,ScheduledRoutineData routine,
        PlanNode root,DateOnly day)
    {
        var id=routine.Id;
        var selected=data.RoutineDates.FirstOrDefault(d=>d.RoutineId==id && d.Date==day);
        var classification=ScheduleRules.Classify(day,data.Settings,
            data.DayOverrides.FirstOrDefault(d=>d.Date==day),data.BankHolidays.Any(b=>b.Date==day));
        if (!(selected?.IsIncluded ?? ScheduleRules.Matches(routine,day,classification.Holiday,classification.Workday))) return null;
        var node=PlanTiming.ForOccurrence(root,routine,selected,day);
        var done=state.Completions.Where(c=>c.Kind=="R" && c.Id==id && c.Origin==day).Select(c=>c.Path).ToHashSet();
        var prefix=$"R:{id}:{day:yyyy-MM-dd}:";
        foreach (var session in state.Sessions ?? [])
            if (session.IsFinalized && session.SessionKey.StartsWith(prefix,StringComparison.Ordinal))
                done.Add(session.SessionKey[prefix.Length..]);
        var items=ReminderSchedule.Placements(node,done.Contains);
        return new("R",id,day,node.Title,node.Start,true,node.Type!="Workout",
            node.Type=="Workout" ? done.Contains("root") : items.Length>0 && items.All(i=>i.Done),items);
    }

    public static List<ReminderPlan> Entries(PlanStateData state,PlannerEntrySnapshot snapshot,int id,
        DateOnly start,DateOnly end,bool editor,DateTimeOffset now)
    {
        var result=new List<ReminderPlan>();
        var entry=snapshot.Entries.FirstOrDefault(e=>e.Id==id);
        if (entry == null)
        {
            if (editor) throw new ArgumentException("This plan is no longer available.");
            return result;
        }
        var rules=new EntryRules(snapshot,now);
        var permanent=entry.Type=="P";
        var list=entry.Type is "P" or "O" or "R";
        var times=state.Timings.Find(t=>t.Kind=="E" && t.Id==id)?.Times ?? [];
        var links=(state.PermanentDates??[]).Where(l=>l.EntryId==id).ToDictionary(l=>l.Date);
        var spanDays=list && !permanent ? Math.Min(30,1+times.Values.DefaultIfEmpty().Max()/1440) : 0;
        for (var day=editor ? start : end.AddDays(-spanDays-2); day<=end; day=day.AddDays(1))
        {
            var scheduled=permanent ? links.ContainsKey(day) : rules.Occurs(entry,day);
            if (!scheduled) continue;
            if (!editor && entry.Type=="R" && entry.IsRecurring && !rules.Active(entry,day)) continue;
            result.Add(ProjectEntry(day,true));
            if (editor) return result;
        }
        if (editor && result.Count==0) result.Add(ProjectEntry(start,false));
        return result;

        ReminderPlan ProjectEntry(DateOnly day,bool scheduled)
        {
            var time=permanent ? links.GetValueOrDefault(day)?.Time : rules.Times(entry,day).Start;
            var minute=time==null ? (int?)null : (int)EntryRules.ParseTime(time).ToTimeSpan().TotalMinutes;
            var completed=entry.Type=="A" ? entry.Outcomes.Any(o=>o.Date==day && o.IsFulfilled) : rules.Completed(entry,day);
            Placement[] items=[];
            if (list)
            {
                var node=PlanTreeService.EntryTree(entry,permanent ? [] : times);
                if (!permanent && minute.HasValue)
                {
                    PlanTiming.Shift(node,minute.Value-(node.Start ?? 0));
                    node.Start=minute;
                }
                if (permanent || time==null && entry.Dates.Any(d=>d.Date==day && d.OverrideTime)) node.Start=null;
                var checks=entry.Type=="R" && entry.IsScheduled
                    ? entry.Progress.Where(p=>p.Date==day).Select(p=>p.ItemId)
                    : entry.Items.Where(i=>i.IsChecked).Select(i=>i.Id);
                var paths=checks.Select(i=>"root/i"+i.ToString("D")).ToHashSet();
                items=ReminderSchedule.Placements(node,p=>completed || paths.Contains(p));
                completed |= items.Length>0 && items.All(i=>i.Done);
            }
            return new("E",id,day,entry.Title,minute,scheduled,list,completed,items,entry.Type=="A" && time==null,permanent);
        }
    }
}
