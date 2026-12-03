// Validates scope and user intent before transactional plan-feature commands.
using System.Text.Json;
using Planner.Business.Models.Plans;
using Planner.Business.Models.Entries;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Entries;
using Planner.DataAccess.Repositories;
namespace Planner.Business.Services;

/// <summary>Owns permanent-list date links, source retirement and appointment occurrence transfer.</summary>
public sealed class PlanFeatureService(IPlanRepository plans,IPlannerEntryRepository entries,TimeProvider clock)
{
    private static string Hex(string? value)=>"0x"+Convert.ToHexString(PlannerEntryService.Version(value));
    public Task<JsonElement> AssignmentAsync(string kind,int id,CancellationToken token)
        => plans.FeatureAsync("ReadAssignment", new {kind,id},token);

    public Task<JsonElement> SaveAssignmentAsync(SaveAssignment input,CancellationToken token)
    {
        input.Schedule.Validate(Today,ScheduleRules.MaxDate(Today));
        return plans.FeatureAsync("SaveAssignment",new {input.Kind,input.Id,version=Hex(input.Version),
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
        var definition=new EntryDefinition {Type="A",Title=source.Title,Date=input.Date,IsScheduled=true,SameTimeEveryDay=true,
            IsAllDay=source.IsAllDay,Time=source.IsAllDay?null:input.Time,EndTime=source.IsAllDay?null:input.EndTime,Location=source.Location,Attendees=source.Attendees};
        PlannerEntryService.Validate(definition,null,new(Today,rules.MaxDate,Convert.ToBase64String(data.Settings.Version)));
        return await plans.FeatureAsync("Transfer",new {id=input.Id,sourceDate=input.SourceDate,date=input.Date,mode=input.Mode,token=input.Token,
            version=Hex(input.Version),calendarVersion=Hex(input.CalendarVersion),definition,request=input},token);
    }
}
