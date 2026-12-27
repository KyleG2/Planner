// Validates scope and user intent before transactional plan-feature commands.
using System.Text.Json;
using Planner.Business.Models.Plans;
using Planner.Business.Models.Entries;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Entries;
using Planner.DataAccess.Repositories;
namespace Planner.Business.Services;

/// <summary>Owns permanent-list date links, source retirement and appointment occurrence transfer.</summary>
public sealed class PlanFeatureService(IPlanRepository plans,IPlannerEntryRepository entries,TimeProvider clock,PlanTreeService? trees=null)
{
    private static string Hex(string? value)=>"0x"+Convert.ToHexString(PlannerEntryService.Version(value));
    public async Task<JsonElement> AssignmentAsync(string kind,int id,CancellationToken token)
    {
        var snapshot=await plans.FeatureAsync("ReadAssignment",new {kind,id},token);
        if(kind!="R" || trees is null) return snapshot;
        var root=(await trees.GetAsync(kind,id,token)).Root;
        var result=System.Text.Json.Nodes.JsonNode.Parse(snapshot.GetRawText())!;
        var parents=new Dictionary<string,string[]>();
        void IndexContainers(PlanNode node,string[] path)
        {
            if(node.ReadOnly)return;
            if(node.Type=="Container") {
                parents[node.Key]=path;
                path=[..path,node.Key];
            }
            foreach(var child in node.Children)IndexContainers(child,path);
        }
        IndexContainers(root,[]);
        result["timing"]=JsonSerializer.SerializeToNode(new {
            start=PlanTiming.Anchor(root),end=PlanTiming.End(root),
            containers=PlanTiming.All(root).Where(n=>n.Type=="Container"&&!n.ReadOnly&&PlanTiming.Anchor(n)!=null)
                .Select(n=>new {key=n.Key,title=n.Title,parents=parents[n.Key],start=PlanTiming.Anchor(n),end=PlanTiming.End(n)})
        });
        return JsonSerializer.SerializeToElement(result);
    }

    public async Task<JsonElement> SaveAssignmentAsync(SaveAssignment input,CancellationToken token)
    {
        input.Schedule.Validate(Today,ScheduleRules.MaxDate(Today));
        if(input.Kind=="R" && trees is not null)
            PlanTiming.ValidateSchedule((await trees.GetAsync("R",input.Id,token)).Root,input.Schedule,Today);
        return await plans.FeatureAsync("SaveAssignment",new {input.Kind,input.Id,version=Hex(input.Version),
            calendarVersion=Hex(input.CalendarVersion),input.Schedule},token);
    }

    public Task<JsonElement> RenameAsync(RenameSource input,CancellationToken token)
    {
        if (input.Kind is not ("R" or "E") || input.Title?.Trim().Length is not (>=1 and <=150))
            throw new ArgumentException("Enter a title of 1 to 150 characters.");
        return plans.FeatureAsync("RenameSource",new {input.Kind,input.Id,version=Hex(input.Version),title=input.Title.Trim()},token);
    }

    /// <summary>Loads an owned permanent-list definition and its scheduled links.</summary>
    public async Task<object> ListDatesAsync(int id,CancellationToken token)
    {
        var entry=(await entries.GetAsync(id,token)).Entries.Single();
        if(entry.Type!="P")throw new ArgumentException("Choose a permanent list.");
        return new {entry.Version,dates=(await plans.GetAsync(token)).PermanentDates?.Where(d=>d.EntryId==id).OrderBy(d=>d.Date).ToArray()??[]};
    }
    private DateOnly Today=>DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(clock.GetUtcNow(),"Europe/London").DateTime);
    /// <summary>Validates list/date/time and lets SQL enforce the source version atomically.</summary>
    public Task<JsonElement> ScheduleAsync(SchedulePermanentList input,CancellationToken token)
    {
        if(input.Id<1||input.Date<Today||input.Date>ScheduleRules.MaxDate(Today))throw new ArgumentException("Choose a current or future list date.");
        var time=string.IsNullOrWhiteSpace(input.Time)?null:EntryRules.ParseTime(input.Time).ToString("HH:mm");
        return plans.FeatureAsync("ListDate",new {id=input.Id,date=input.Date,time,remove=input.Remove,version=Hex(input.Version)},token);
    }
    /// <summary>Retires a definition while retaining captured history unless Remove everywhere is explicit.</summary>
    public Task<JsonElement> RetireAsync(RetirePlan input,CancellationToken token)
    {
        if(input.Kind is not ("R" or "E")||input.Id<1)throw new ArgumentException("Choose a routine or entry.");
        if (input.DraftId.HasValue != (input.DraftVersion is not null) || input.DraftId == Guid.Empty)
            throw new ArgumentException("Choose the draft and its version together.");
        return plans.FeatureAsync("Retire",new {kind=input.Kind,id=input.Id,version=Hex(input.Version),removeHistory=input.RemoveHistory,
            calendarVersion=input.Kind=="E"?Hex(input.CalendarVersion):null,
            draftId=input.DraftId,draftVersion=input.DraftId.HasValue?Hex(input.DraftVersion):null},token);
    }
    /// <summary>Copies server-owned appointment details into an independent dated definition.</summary>
    public async Task<JsonElement> TransferAsync(TransferAppointment input,CancellationToken token)
    {
        if(input.Id<1||input.Mode is not ("Move" or "Copy")||input.Token==Guid.Empty)throw new ArgumentException("Choose Move or Copy and a valid transfer token.");
        var recovered=await plans.FeatureAsync("TransferResult",new {id=input.Id,token=input.Token,request=input},token);
        if(recovered.ValueKind!=JsonValueKind.Null)return recovered;
        if(input.Date<Today||input.Date>ScheduleRules.MaxDate(Today)||input.Mode=="Move"&&input.SourceDate<Today)
            throw new ArgumentException("Choose a current/future destination. Past appointments can be copied, preserving history.");
        var data=await entries.GetAsync(input.Id,token);var source=data.Entries.Single();
        var rules=new EntryRules(data,clock.GetUtcNow());
        if(source.Type!="A"||!rules.Occurs(source,input.SourceDate))throw new ArgumentException("Choose an existing appointment occurrence.");
        var allDay=rules.Times(source,input.SourceDate).Start is null;
        var definition=new EntryDefinition {Type="A",Title=source.Title,Date=input.Date,IsScheduled=true,SameTimeEveryDay=true,
            IsAllDay=allDay,Time=allDay?null:input.Time,EndTime=allDay?null:input.EndTime,Location=source.Location,Attendees=source.Attendees};
        PlannerEntryService.Validate(definition,null,new(Today,rules.MaxDate,Convert.ToBase64String(data.Settings.Version)));
        return await plans.FeatureAsync("Transfer",new {id=input.Id,sourceDate=input.SourceDate,date=input.Date,mode=input.Mode,token=input.Token,
            version=Hex(input.Version),calendarVersion=Hex(input.CalendarVersion),definition,request=input},token);
    }
}
