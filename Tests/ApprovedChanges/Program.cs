// Database-free regressions for historical meaning, stable draft identity and EF ownership guards.
// A successful run is not a substitute for the restricted-role SQL acceptance script.
using System.Text.Json;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Planner.Business.Models.Drafts;
using Planner.Business.Models.Plans;
using Planner.DataAccess.Contracts.Schedule;
using Planner.DataAccess.Contracts.Entries;
using Planner.Business.Services;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Contracts.Habits;
using Planner.DataAccess.EntityFramework;

var checks=0;
void Check(bool value,string message){if(!value)throw new Exception(message);checks++;}
void Reject(Action action,string message){try{action();}catch(ArgumentException){checks++;return;}throw new Exception(message);}
T Clone<T>(T value)=>JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value))!;
var month=new DateOnly(2026,11,1);var today=new DateOnly(2026,11,24);
var identity=Guid.NewGuid();var baseline=new HabitDefinition{Id=identity,Title="Read",Kind="number"};
var book=new HabitBook{Month=month,Definitions=[baseline],Records=[new(){HabitId=identity,Date=month,Value="10"}]};
var unused=new HabitDefinition {Id=Guid.NewGuid(),Title="Tomorrow",EffectiveFrom=today.AddDays(1)};
var deletionBook=new HabitBook {Month=month,Definitions=[baseline,unused]};
Check(HabitTimeline.DeleteUnused(deletionBook,unused.Id).Single().Id==baseline.Id,"Unused future habit was not removed");
Check(HabitTimeline.DeleteUnused(deletionBook,baseline.Id).Single().Id==unused.Id,"An older habit with no records could not be deleted");
baseline.RetiredFrom=today.AddDays(-1);
Check(HabitTimeline.DeleteUnused(deletionBook,baseline.Id).Single().Id==unused.Id,"An unused retired habit could not be deleted");
baseline.RetiredFrom=null;
Reject(()=>HabitTimeline.DeleteUnused(book,baseline.Id),"A habit with older results was removed");
deletionBook.Records.Add(new HabitRecord {HabitId=unused.Id,Date=today,Value="Y"});
Reject(()=>HabitTimeline.DeleteUnused(deletionBook,unused.Id),"Habit with a concurrent first record was removed");
deletionBook.Records[0].Value=null;
Reject(()=>HabitTimeline.DeleteUnused(deletionBook,unused.Id),"A habit with a cleared result was removed");
deletionBook.Records.Clear();
baseline.Dependencies.Add(new("number",HabitId:unused.Id));
Reject(()=>HabitTimeline.DeleteUnused(deletionBook,unused.Id),"A dependent habit lost its source");
baseline.Dependencies.Clear();

var max=today.AddMonths(24);
var schedule=new AssignmentSchedule{Repeat=true,WeekdayMask=2,SameTimeEveryDay=false,Times=[new(1,"09:30")],Dates=[new(today,Time:null,OverrideTime:true)]};
schedule.Validate(today,max);checks++;
schedule.OnlyOccurrence=today.AddDays(1);
Reject(()=>schedule.Validate(today,max),"Scope allowed changing an unrelated date");
schedule.OnlyOccurrence=null;
schedule.Dates.Add(new(today));
Reject(()=>schedule.Validate(today,max),"Duplicate date was accepted");

var settings=new PlannerSettingsData(false,"scotland",31,[],null,null);
var rules=new EntryRules(new PlannerEntrySnapshot(settings,[],[],[]),new DateTimeOffset(2026,11,24,10,0,0,TimeSpan.Zero));
var series=new PlannerEntryData {Type="T",IsRecurring=true,IsScheduled=true,CreatedDate=month,RuleFrom=today,WeekdayMask=127,
    Time="08:00",Dates=[new(today.AddDays(-2),true,true,"07:30"),new(today.AddDays(1),true,true,null)]};
Check(!rules.Occurs(series,today.AddDays(-1))&&rules.Occurs(series,today.AddDays(-2)),"Series edit rewrote membership before the boundary");
Check(rules.Times(series,today.AddDays(1)).Start is null && rules.Times(series,today).Start=="08:00","Explicit untimed date lost its override");
var rootTiming=new PlanNode {Start=22*60,Children=[new PlanNode {Start=1440+7*60}]};
var routineTiming=new ScheduledRoutineData(1,"Overnight","Regular",DateTime.UtcNow,null,null,127,null,0,ScheduleOptions:"{\"sameTimeEveryDay\":true,\"time\":\"23:00\"}");
var placement=PlanTiming.ForOccurrence(rootTiming,routineTiming,null,today);
Check(placement.Start==23*60&&placement.Children[0].Start==1440+8*60&&rootTiming.Children[0].Start==1440+7*60,"Occurrence clock changed the reusable tree or lost the overnight offset");

var inheritedTree=new PlanNode{Children=[
    new(){Type="Step",Key="free"},
    new(){Type="Container",Key="r2",Children=[new(){Type="Step",Start=420},new(){Type="Step",Start=445}]},
    new(){Type="Step",Start=510}]};
var autoPlan=PlanTiming.Place(inheritedTree,null,null,today);
Check(autoPlan.Start==420 && PlanTiming.Flatten(autoPlan)[0].Minutes==null,"Inherit first timed step without assigning untimed actions");
var offsets=new AssignmentSchedule { ContainerShifts=[new("r2",10,today,false),new("r2",15,today,true)] };
var shiftedPlan=PlanTiming.Place(inheritedTree,offsets,"23:30",today,true);
Check(PlanTiming.Flatten(shiftedPlan).Select(l=>l.Minutes).SequenceEqual(new int?[]{null,1425,1450,1500}),"Container shift compounded incorrectly across midnight");
Check(PlanTiming.Place(inheritedTree,offsets,null,today.AddDays(1)).Start==430 && inheritedTree.Start==null &&
    inheritedTree.Children[1].Children[0].Start==420,"Series adjustment changed its source or single-date override leaked");
Reject(()=>PlanTiming.Place(inheritedTree,new(){ContainerShifts=[new("r2",90,today,true)]},null,today,true),"Conflicting adjustment accepted");
Check(PlanTiming.Place(inheritedTree,null,null,today).Start==420,"Reset did not restore original times");

var edited=Clone(baseline);edited.Title="Pages read";
var revised=HabitTimeline.Apply(book,[edited],month,today,today);
Check(HabitTimeline.At(revised[0],today.AddDays(-1))!.Title=="Read","Historical title changed");
Check(HabitTimeline.At(revised[0],today)!.Title=="Pages read","New title missing on effective date");
Check(book.Definitions[0].Title=="Read"&&book.Records.Single().Value=="10","Applying changes mutated persisted input");
Reject(()=>HabitTimeline.Apply(book,[edited],month,today.AddDays(-1),today),"Past definition change accepted");
Reject(()=>HabitTimeline.Apply(book,[edited],month,month.AddMonths(1),today),"Next-month effective date accepted");
var added=new HabitDefinition{Id=Guid.NewGuid(),Title="Walk"};
var additions=HabitTimeline.Apply(book,[baseline,added],month,today,today);
Check(HabitTimeline.At(additions[1],today.AddDays(-1)) is null,"New habit counted before addition");
Check(HabitTimeline.At(additions[1],today) is not null,"New habit missing at inclusive start");
var retired=HabitTimeline.Apply(book,[],month,today,today).Single();
Check(HabitTimeline.At(retired,today.AddDays(-1)) is not null&&HabitTimeline.At(retired,today) is null,"Retirement boundary is wrong");
var otherKind=Clone(baseline);otherKind.Kind="time";
var kinds=HabitTimeline.Apply(book,[otherKind],month,today,today);
Check(kinds.Count==2&&kinds[1].Id!=identity&&kinds[0].RetiredFrom==today,"Kind change reused historical identity");
Check(HabitTimeline.At(kinds[0],today.AddDays(-1))!.Kind=="number"&&HabitTimeline.At(kinds[1],today.AddDays(-1)) is null,"Kind change reinterpreted old values");
var future=today.AddDays(3);var futureList=HabitTimeline.Apply(book,[edited],month,future,today);
var scheduled=new HabitBook{Month=month,Definitions=futureList};
var unchanged=HabitTimeline.Apply(scheduled,Clone(futureList),month,today,today);
Check(HabitTimeline.At(unchanged[0],today)!.Title=="Read"&&HabitTimeline.At(unchanged[0],future)!.Title=="Pages read","Unrelated save moved a future revision earlier");
var cancelled=HabitTimeline.CancelVersion(scheduled,identity,future,today);
Check(HabitTimeline.At(cancelled[0],future)!.Title=="Read","Future revision cancellation failed");
Reject(()=>HabitTimeline.CancelVersion(scheduled,identity,today,today),"Effective history was cancelled");
var futureKind=HabitTimeline.Apply(book,[otherKind],month,future,today);
var undoKind=HabitTimeline.CancelVersion(new(){Month=month,Definitions=futureKind},identity,future,today);
Check(undoKind.Count==1&&undoKind[0].Id==identity&&undoKind[0].RetiredFrom is null&&HabitTimeline.At(undoKind[0],future)!.Kind=="number","Cancelling kind change did not restore the original definition atomically");
var undoReplacement=HabitTimeline.CancelVersion(new(){Month=month,Definitions=futureKind},futureKind[1].Id,future,today);
Check(undoReplacement.Count==1&&undoReplacement[0].RetiredFrom is null,"Cancelling the replacement failed to restore the old habit");
var pendingAddition=HabitTimeline.Apply(book,[baseline,added],month,future,today);
Check(HabitTimeline.CancelVersion(new(){Month=month,Definitions=pendingAddition},added.Id,future,today).Count==1,"Future addition could not be cancelled");
var kindAdded=Clone(pendingAddition);kindAdded[1].Kind="number";
var changedAddition=HabitTimeline.Apply(new(){Month=month,Definitions=pendingAddition},kindAdded,month,future,today);
var undoAddedKind=HabitTimeline.CancelVersion(new(){Month=month,Definitions=changedAddition},added.Id,future,today);
Check(undoAddedKind.Count==2&&undoAddedKind.Single(h=>h.Id==added.Id).Kind=="success"&&undoAddedKind.Single(h=>h.Id==added.Id).RetiredFrom is null,"Cancelling kind change also cancelled the original future addition");
Reject(()=>HabitTimeline.Apply(new(){Month=month,Definitions=pendingAddition},kindAdded,month,today,today),"Editing a future addition moved its start earlier");
var pendingRetirement=HabitTimeline.Apply(book,[],month,future,today);
Check(HabitTimeline.CancelVersion(new(){Month=month,Definitions=pendingRetirement},identity,future,today)[0].RetiredFrom is null,"Future retirement could not be cancelled");
var source=new HabitBook{Month=month,Definitions=[retired,..futureList]};
var setup=HabitTimeline.Setup(source);
Check(setup.Count==1&&setup[0].Title=="Pages read"&&setup[0].Versions.Count==0&&setup[0].EffectiveFrom is null,"Month-end copy retained history or retired habits");
var late=new HabitDefinition { Id=Guid.NewGuid(),Title="Late entry",Kind="number",EffectiveFrom=today };
Check(HabitTimeline.ForRecord(late,today.AddDays(-5),today)?.Title=="Late entry","New number accepts earliest correction");
Check(HabitTimeline.ForRecord(late,today.AddDays(-6),today)==null,"Six days ago is frozen");
Check(HabitTimeline.ForRecord(late,today.AddDays(1),today)==null,"Tomorrow is not editable");
Check(HabitTimeline.ForRecord(unused,today,today)==null,"Future start is not moved");
Check(HabitTimeline.ForRecord(kinds[1],today.AddDays(-1),today)==null,"Type replacements retain their boundary");
var lateRevision=Clone(late);
lateRevision.Versions=[new(today,"First meaning","number","all",[]),new(today.AddDays(1),"Next meaning","number","all",[])];
HabitTimeline.ExtendTo(lateRevision,today.AddDays(-5));
Check(HabitTimeline.At(lateRevision,today.AddDays(-5))?.Title=="First meaning" &&
      HabitTimeline.At(lateRevision,today.AddDays(1))?.Title=="Next meaning","Backfill preserves meaning");
var lateSuccess=new HabitDefinition{Id=Guid.NewGuid(),Title="Stretch",EffectiveFrom=month.AddDays(29)};
var earlier=new HabitDefinition{Id=Guid.NewGuid(),Title="Rest",EffectiveFrom=month.AddDays(25),RetiredFrom=month.AddDays(29)};
var noLogs=new HabitBook{Id=Guid.NewGuid(),Version="ver",Month=month,Definitions=[late,lateSuccess,earlier]};
var reuse=new SaveHabitBook(Guid.NewGuid(),month.AddMonths(1),"December","Europe/London",null,[],null,noLogs.Id,noLogs.Version);
Check(HabitService.CopySetup(reuse,[noLogs]).Select(h=>h.Title).SequenceEqual(["Late entry","Stretch"]),"Unlogged number and success definitions survive month reuse");
Check(HabitTimeline.Earlier(noLogs).Single().Title=="Rest" && HabitService.CopySetup(reuse with { ImportEarlierHabitIds=[earlier.Id] },[noLogs]).Count==3,"Optional earlier definition copied without results");
Check(HabitService.NavigationFrom([noLogs],new DateOnly(2026,12,2))==new DateOnly(2026,11,27),"Previous month remains available during correction window");
var copied=HabitService.Snapshot(setup);
Check(copied[0].Id!=setup[0].Id&&setup[0].Id==identity,"Copy did not create independent identity");
var bogusHistory=Clone(edited);bogusHistory.Versions=[new(month,"Forged past","time","all",[])];
var guarded=HabitTimeline.Apply(book,[bogusHistory],month,today,today);
Check(HabitTimeline.At(guarded[0],month)!.Title=="Read","Client rewrote authoritative history");

var original=new StructuralDraft{Title="Morning",Nodes=[new(){Key="r10",Kind="Step",Title="Tea"},new(){Key="r11",Kind="Container",Title="Prepare",ContainerId=5,Children=[new(){Key="c12",Title="Keys"}]}]};
var draft=Clone(original);draft.Nodes[0].Title="Coffee";draft.Nodes.Add(new(){Title="Leave"});
StructuralDraftService.ValidateShape(original,draft,"R",1);StructuralDraftService.ValidateComplete(draft,"R");checks++;
Check(StructuralDraftService.Flatten(draft).Select(n=>n.Key).Contains("c12"),"Unchanged child lost identity");
var duplicate=Clone(draft);duplicate.Nodes.Add(Clone(duplicate.Nodes[0]));Reject(()=>StructuralDraftService.ValidateShape(original,duplicate,"R",1),"Duplicate placement accepted");
var moved=Clone(original);moved.Nodes[1].Children.Add(moved.Nodes[0]);moved.Nodes.RemoveAt(0);Reject(()=>StructuralDraftService.ValidateShape(original,moved,"R",1),"Existing placement moved parent without new identity");
var forged=Clone(draft);forged.Nodes.Add(new(){Key="r999",Title="Foreign"});Reject(()=>StructuralDraftService.ValidateShape(original,forged,"R",1),"Foreign placement ID accepted");
var changedType=Clone(draft);changedType.Type="Gym";Reject(()=>StructuralDraftService.ValidateShape(original,changedType,"R",1),"Saved routine type changed");
var invalidChild=Clone(draft);invalidChild.Nodes[0].Children.Add(new(){Title="Invalid"});Reject(()=>StructuralDraftService.ValidateShape(original,invalidChild,"R",1),"Step acquired children");
var empty=Clone(draft);empty.Nodes[0].Title="";StructuralDraftService.ValidateShape(original,empty,"R",1);checks++;
Reject(()=>StructuralDraftService.ValidateComplete(empty,"R"),"Incomplete draft was publishable");
var times=Clone(draft);times.Nodes[0].Start=600;times.Nodes[1].Start=500;Reject(()=>StructuralDraftService.ValidateComplete(times,"R"),"Reversed times accepted");
var permanent=new StructuralDraft{Title="Bucket list",Type="P",Start=600,Entry=new(){Type="P"}};
Reject(()=>StructuralDraftService.ValidateComplete(permanent,"E"),"Permanent list accepted planned times");
var listId=Guid.NewGuid();var list=new StructuralDraft{Title="Trip",Type="R",Entry=new(){Type="R",Title="Trip"},Nodes=[new(){Key="i"+listId,Kind="To-do",Title="Passport"}]};
var listEdit=Clone(list);listEdit.Nodes[0].Title="Find passport";StructuralDraftService.ValidateShape(list,listEdit,"E",2);
Check(listEdit.Nodes[0].Key=="i"+listId,"Edited list item lost its progress identity");

var owner=new Owner(Guid.NewGuid());var options=new DbContextOptionsBuilder<PlanningDbContext>().UseSqlServer("Server=unavailable;Database=OfflineModel;Integrated Security=true;TrustServerCertificate=true").AddInterceptors(new StopDatabase()).Options;
using(var db=new PlanningDbContext(options,owner)){
    Check(db.Model.FindEntityType(typeof(EditorDraftRow))!.FindProperty("Version")!.IsConcurrencyToken,"EF rowversion is not a concurrency token");
    Check(db.Model.GetEntityTypes().Count()==9,"Unexpected inherited EF table mapping");
    var utc=db.Model.FindEntityType(typeof(RoutineRow))!.FindProperty("CreatedOn")!.GetValueConverter()!;
    Check(((DateTime)utc.ConvertFromProvider(new DateTime(2026,11,24))!).Kind==DateTimeKind.Utc,"EF changed the UTC timestamp contract");
    var sql=db.Routines.Where(r=>r.Id==1).ToQueryString();
    Check(sql.Contains("OwnerId")&&sql.Contains(owner.Id.ToString()),"EF read lost account filter");
    var row=new EditorDraftRow{Id=Guid.NewGuid(),OwnerId=Guid.NewGuid()};db.Drafts.Add(row);
    try{db.SaveChanges();}catch(DatabaseForbidden){} // Guard must stamp before provider access.
    Check(row.OwnerId==owner.Id,"EF insert did not stamp authenticated owner");
}
using(var db=new PlanningDbContext(options,owner)){
    var row=new EditorDraftRow{Id=Guid.NewGuid(),OwnerId=Guid.NewGuid()};db.Attach(row);row.Working="{\"changed\":true}";
    try{db.SaveChanges();throw new Exception("Cross-owner update accepted");}catch(UnauthorizedAccessException){checks++;}
}
using(var db=new PlanningDbContext(options,owner)){
    db.Routines.Add(new(){Name="Bypass"});try{db.SaveChanges();throw new Exception("Graph write bypassed transactional commands");}catch(InvalidOperationException e)when(e.Message.Contains("atomic planning")){checks++;}
}
using(var db=new PlanningDbContext(options,owner)){
    var row=new EditorDraftRow{Id=Guid.NewGuid(),OwnerId=owner.Id};db.Attach(row);row.Original="{\"forged\":true}";
    try{db.SaveChanges();throw new Exception("EF changed an immutable baseline");}catch(InvalidOperationException e)when(e.Message.Contains("immutable")){checks++;}
}
using(var db=new PlanningDbContext(options,new Owner(Guid.Empty))){try{_ = db.Routines.ToQueryString();throw new Exception("Anonymous EF query accepted");}catch(InvalidOperationException e)when(e.InnerException is UnauthorizedAccessException){checks++;}catch(UnauthorizedAccessException){checks++;}}
Console.WriteLine($"{checks} historical-habit, draft-identity and EF model checks passed.");
sealed record Owner(Guid Id):IPlannerOwner;
sealed class DatabaseForbidden:Exception;
sealed class StopDatabase:DbConnectionInterceptor {
    public override InterceptionResult ConnectionOpening(DbConnection connection,ConnectionEventData data,InterceptionResult result)=>throw new DatabaseForbidden();
}
