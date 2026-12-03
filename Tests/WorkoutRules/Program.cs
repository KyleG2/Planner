// Tests/WorkoutRules/Program.cs
// Database-free assertions for strength set validation, overnight duration and daylight-saving time
// conversion.

using Planner.Business.Models.Workouts;
using Planner.Business.Services;

var checks = 0;
// Fails the harness immediately when the stated invariant is false.
void Assert(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
// Checks that the supplied invalid operation is rejected rather than silently accepted.
void Reject(Action action, string message) { try { action(); } catch (ArgumentException) { checks++; return; } throw new Exception(message); }
// Builds an exercise-entry fixture with a fresh client ID and the supplied sets.
WorkoutItemInput Entry(params WorkoutSetInput[] sets) => new() { Id=Guid.NewGuid(), ExerciseId=1, Sets=sets.ToList() };
var empty = WorkoutService.ValidateItems([]);
Assert(empty.Count==0, "Empty draft workouts are valid.");
var draft = WorkoutService.ValidateItems([Entry(new WorkoutSetInput(null,null))]);
Assert(draft[0].Sets[0].Reps==0 && draft[0].Sets[0].Weight==0, "Blank fields must default to zero.");
Assert(draft[0].Position==1 && draft[0].Sets[0].SetNumber==1, "Positions start at one.");
var restEntry = Entry(new WorkoutSetInput(8,20)); restEntry.RestSeconds = 125;
Assert(WorkoutService.ValidateItems([restEntry])[0].RestSeconds==125, "Rest duration must survive validation.");
restEntry.RestSeconds = -1;
Reject(()=>WorkoutService.ValidateItems([restEntry]), "Negative rest duration accepted.");
Reject(()=>WorkoutService.ValidateItems(null), "Null item list accepted.");
Reject(()=>WorkoutService.ValidateItems([Entry()]), "Zero sets accepted.");
Reject(()=>WorkoutService.ValidateItems([Entry(Enumerable.Repeat(new WorkoutSetInput(1,1),6).ToArray())]), "Six sets accepted.");
Reject(()=>WorkoutService.ValidateItems([Entry(new WorkoutSetInput(-1,0))]), "Negative reps accepted.");
Reject(()=>WorkoutService.ValidateItems([Entry(new WorkoutSetInput(101,0))]), "101 reps accepted.");
Reject(()=>WorkoutService.ValidateItems([Entry(new WorkoutSetInput(1,-1))]), "Negative weight accepted.");
Reject(()=>WorkoutService.ValidateItems([Entry(new WorkoutSetInput(1,1.001m))]), "Excess precision accepted.");
Reject(()=>WorkoutService.ValidateItems([Entry(new WorkoutSetInput(1,1000000))]), "Weight beyond SQL precision accepted.");
Reject(()=>WorkoutService.ValidateItems([Entry(new WorkoutSetInput(1,10),new(1,5))]), "Different weights accepted without dropsets.");
var dropset=Entry(new WorkoutSetInput(100,999999.99m),new(null,20),new(5,10),new(0,0),new(null,null)); dropset.AllowDropsets=true;
var validated=WorkoutService.ValidateItems([dropset]);
Assert(validated[0].Sets.Count==5 && validated[0].Sets[1].Reps==0, "Draft must retain unfinished sets and interior zero reps.");
Assert(validated[0].Sets[2].Weight==10, "Per-set weights lost.");
Reject(()=>WorkoutService.ValidateItems([dropset,dropset]), "Duplicate item IDs accepted.");
var duplicateExercise=WorkoutService.ValidateItems([Entry(new WorkoutSetInput(5,0)),Entry(new WorkoutSetInput(10,0))]);
Assert(duplicateExercise.Count==2 && duplicateExercise[1].Position==2, "Repeated exercise entries must be preserved.");
Reject(()=>WorkoutService.ValidateItems(Enumerable.Range(0,101).Select(_=>Entry(new WorkoutSetInput(1,1))).ToList()), "101 entries accepted.");
var overnight=WorkoutService.WorkoutTimes(new(2026,9,13),"Europe/London","23:30","00:15");
Assert((overnight.Finish-overnight.Start)?.TotalMinutes==45, "Overnight workout duration wrong.");
Assert(overnight.Start.Kind==DateTimeKind.Utc && overnight.Start.Hour==22, "UK summer offset wrong.");
var winter=WorkoutService.WorkoutTimes(new(2026,1,13),"Europe/London","10:00",null);
Assert(winter.Start.Hour==10 && winter.Finish==null, "Winter / unfinished conversion wrong.");
var spring=WorkoutService.WorkoutTimes(new(2026,3,29),"Europe/London","00:30","02:30");
Assert((spring.Finish-spring.Start)?.TotalMinutes==60, "Spring clock change duration wrong.");
var autumn=WorkoutService.WorkoutTimes(new(2026,10,25),"Europe/London","00:30","02:30");
Assert((autumn.Finish-autumn.Start)?.TotalMinutes==180, "Autumn clock change duration wrong.");
Reject(()=>WorkoutService.WorkoutTimes(new(2026,3,29),"Europe/London","01:30",null), "Nonexistent spring start accepted.");
Reject(()=>WorkoutService.WorkoutTimes(new(2026,3,29),"Europe/London","00:30","01:30"), "Nonexistent spring finish accepted.");
Reject(()=>WorkoutService.WorkoutTimes(new(2026,9,13),"Europe/London","24:00",null), "Invalid start accepted.");
Reject(()=>WorkoutService.WorkoutTimes(new(2026,9,13),"Europe/London","10:00","bad"), "Invalid finish accepted.");
Reject(()=>WorkoutService.WorkoutTimes(new(2026,9,13),"Invalid/Zone","10:00",null), "Unknown timezone accepted.");
// Routine progress selects current exercises, not historical source associations.
var currentRoutine = new Planner.DataAccess.Contracts.Routines.RoutineAggregateData(
    new(8,"Upper body",DateTime.UtcNow,null,2,"Gym"),[],[],
    [new(1,8,"Press",10,3,60,1),new(2,8,"Row",10,3,60,2),new(3,8,"Press",10,3,60,3)],"version");
int[] selectedIds=[];int? routineFilter=-1;int? selectedPage=null;int historyReads=0,routineReads=0;
var catalogue = new Planner.DataAccess.Contracts.Workouts.WorkoutOptionsData([new(1,"Press"),new(2,"Row"),new(3,"Historical exercise")],[]);
var firstPerformance = new Planner.DataAccess.Contracts.Workouts.WorkoutItemData(Guid.NewGuid(),1,"Press",1,1,false,[new(1,8,10)]);
var secondPerformance = firstPerformance with {Id=Guid.NewGuid(),Position=2,Sets=[new(1,12,15)]};
Planner.DataAccess.Contracts.Workouts.WorkoutHistoryRowData HistoryRow(int id,string? source,IReadOnlyList<Planner.DataAccess.Contracts.Workouts.WorkoutItemData> items) =>
    new(new(id,"Session "+id,new(2026,11,19),DateTime.UtcNow,DateTime.UtcNow,null,source,false,false),items);
var comparison = new Planner.DataAccess.Contracts.Workouts.WorkoutHistoryData([new(1,"Press")],
    [HistoryRow(1,null,[firstPerformance,secondPerformance]),HistoryRow(2,"Other routine",[firstPerformance]),HistoryRow(3,"Upper body",[firstPerformance])],3,1,10,1);
var workouts = System.Reflection.DispatchProxy.Create<Planner.DataAccess.Abstractions.Repositories.IWorkoutRepository,HistoryProxy>();
((HistoryProxy)(object)workouts).Call = (method,args) => method.Name switch {
    "GetOptionsAsync" => Task.FromResult(catalogue),
    "HistoryAsync" => ReadHistory(args!),
    _ => throw new Exception("Unexpected workout mutation/read: "+method.Name)
};
Task<Planner.DataAccess.Contracts.Workouts.WorkoutHistoryData> ReadHistory(object?[] args) {
    historyReads++;selectedIds=((IReadOnlyList<int>)args[0]!).ToArray();routineFilter=(int?)args[1];selectedPage=(int?)args[2];
    return Task.FromResult(comparison);
}
var routines = System.Reflection.DispatchProxy.Create<Planner.DataAccess.Abstractions.Repositories.IRoutineRepository,HistoryProxy>();
((HistoryProxy)(object)routines).Call = (method,args) => {
    if(method.Name!="GetByIdAsync"||(int)args![0]! !=8)throw new Exception("Unexpected routine call");
    routineReads++;return Task.FromResult(currentRoutine);
};
var service = new WorkoutService(workouts,TimeProvider.System,routines);
var progress=await service.HistoryAsync(null,8,2,default);
Assert(selectedIds.SequenceEqual(new[]{1,2})&&routineFilter==null&&selectedPage==2,"Current distinct exercise IDs must query all sources on the selected page.");
Assert(ReferenceEquals(progress,comparison)&&progress.Workouts.Count==3&&progress.Workouts[0].Items[1].Sets[0].Reps==12,
    "Standalone/other-routine rows and distinct repeated exercise entries must pass through unchanged.");
currentRoutine=currentRoutine with { GymItems=[new(1,8,"Press",10,3,60,1)] };
await service.HistoryAsync(null,8,null,default);
Assert(selectedIds.SequenceEqual(new[]{1}),"Removed exercises must leave routine-selected history.");
var beforeRoutineReads=routineReads;
await service.HistoryAsync([3],null,1,default);
Assert(selectedIds.SequenceEqual(new[]{3})&&routineReads==beforeRoutineReads,"Removed routine exercises must remain independently searchable.");
var beforeHistoryReads=historyReads;
currentRoutine=currentRoutine with {GymItems=[]};
var emptyHistory=await service.HistoryAsync(null,8,4,default);
Assert(emptyHistory.TotalCount==0&&emptyHistory.PageNumber==1&&historyReads==beforeHistoryReads,"Empty routines return an empty page without querying every workout.");
async Task RejectHistory() {
    try { await service.HistoryAsync(null,8,1,default); }
    catch(ArgumentException) { checks++;return; }
    throw new Exception("Unavailable or mismatched routine accepted.");
}
currentRoutine=currentRoutine with {GymItems=[new(1,8,"Changed catalogue name",10,3,60,1)]};
await RejectHistory();
currentRoutine=currentRoutine with {Routine=currentRoutine.Routine with {TypeCode="Regular"}};
await RejectHistory();
currentRoutine=null!;
await RejectHistory();
Console.WriteLine($"Passed {checks} workout rule checks.");

/// <summary>Strict interface double; unexpected persistence calls fail the service test.</summary>
public class HistoryProxy : System.Reflection.DispatchProxy
{
    public Func<System.Reflection.MethodInfo,object?[]?,object?> Call {get;set;} = null!;
    /// <summary>Dispatches only the explicitly permitted repository reads.</summary>
    protected override object? Invoke(System.Reflection.MethodInfo? method,object?[]? args) => Call(method!,args);
}


