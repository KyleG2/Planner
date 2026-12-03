// Opt-in persisted acceptance on a restored, upgraded database named *_ApprovedChangesTest.
// Supply PLANNER_ACCEPTANCE_CONNECTION via the environment; its value is never printed.
// Creates two synthetic owners and a temporary restricted database principal. Fixture rows remain
// in the test clone for inspection. Never point this harness at an operational database.
using System.Data.Common;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Planner.Business.Models.Drafts;
using Planner.Business.Models.Plans;
using Planner.Business.Services;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Contracts.Drafts;
using Planner.DataAccess.Contracts.Entries;
using Planner.DataAccess.Contracts.Routines;
using Planner.DataAccess.EntityFramework;
using Planner.DataAccess.Exceptions;
using Planner.DataAccess.Infrastructure.Connections;
using Planner.DataAccess.Repositories;

var connectionText=Environment.GetEnvironmentVariable("PLANNER_ACCEPTANCE_CONNECTION")??throw new InvalidOperationException("Set PLANNER_ACCEPTANCE_CONNECTION to a restored, upgraded test clone.");
var settings=new SqlConnectionStringBuilder(connectionText);
if(!settings.InitialCatalog.EndsWith("_ApprovedChangesTest",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("The test database name must end with _ApprovedChangesTest.");
settings.Pooling=false;var adminText=settings.ConnectionString;settings.Pooling=true;var actorText=settings.ConnectionString;
const string principal="PlannerApprovedChangesAcceptance";
var json=new JsonSerializerOptions(JsonSerializerDefaults.Web);var checks=0;var created=false;
void Check(bool value,string message){if(!value)throw new Exception(message);checks++;}
string Encode(object value)=>JsonSerializer.Serialize(value,json);
async Task Admin(string sql){await using var c=new SqlConnection(adminText);await c.OpenAsync();await using var command=new SqlCommand(sql,c);await command.ExecuteNonQueryAsync();}
async Task<object?> Scalar(IPlannerConnectionFactory factory,string sql){await using var c=await factory.OpenConnectionAsync();await using var command=new SqlCommand(sql,c);return await command.ExecuteScalarAsync();}
async Task Denied(IPlannerConnectionFactory factory,string sql){try{await Scalar(factory,sql);}catch(SqlException e)when(e.Number is 229 or 230 or 33504 or 33506){checks++;return;}throw new Exception("Restricted-role operation unexpectedly succeeded.");}
var owner=new Owner(Guid.NewGuid());var other=new Owner(Guid.NewGuid());
var factory=new ActorConnections(actorText,owner);var otherFactory=new ActorConnections(actorText,other);
PlanningDbContext Context(Owner current)=>new(new DbContextOptionsBuilder<PlanningDbContext>().UseSqlServer(actorText)
    .AddInterceptors(new PlanningOwnerInterceptor(current),new ActorRole()).Options,current);
var sqlRoutines=new RoutineRepository(factory);var entries=new PlannerEntryRepository(factory);var plans=new PlanRepository(factory);var publisher=new EditorDraftRepository(factory);
await using var db=Context(owner);await using var otherDb=Context(other);
var efRoutines=new EfRoutineRepository(db,sqlRoutines);var efDrafts=new EfEditorDraftRepository(db,publisher);
var trees=new PlanTreeService(plans,efRoutines,entries);var entryService=new PlannerEntryService(entries,TimeProvider.System);
var service=new StructuralDraftService(efDrafts,efRoutines,entries,entryService,trees,plans);
try{
    await Admin($"IF DATABASE_PRINCIPAL_ID(N'{principal}') IS NOT NULL THROW 51800,'Remove the previous acceptance principal before running again.',1; CREATE USER [{principal}] WITHOUT LOGIN; ALTER ROLE [PlannerApplication] ADD MEMBER [{principal}];");created=true;
    var id=await sqlRoutines.CreateAsync("Acceptance "+owner.Id.ToString("N"),"Regular");
    await using(var c=await factory.OpenConnectionAsync()){
        await using var command=new SqlCommand("DECLARE @v BINARY(8)=(SELECT Version FROM Planning.Routines WHERE Id=@id),@o Planning.ItemPositionList; EXEC Planning.ApplyRoutineEdit @RoutineId=@id,@Action=N'Add',@ExpectedVersion=@v,@Order=@o,@Kind=N'Step',@Value=N'First step',@Position=1;",c);
        command.Parameters.AddWithValue("@id",id);await command.ExecuteNonQueryAsync();
    }
    var legacy=await sqlRoutines.GetByIdAsync(id);var migrated=await efRoutines.GetByIdAsync(id);
    Check(Encode(legacy!)==Encode(migrated!),"EF and procedure aggregates differ");
    foreach(var criteria in new[]{new RoutineSearchCriteriaData(null,null,1,10),new("Acceptance","Regular",1,1),new("%_[]",null,1,10),new(null,"Gym",1,10),new(null,null,99,10)})
        Check(Encode(await sqlRoutines.SearchAsync(criteria))==Encode(await efRoutines.SearchAsync(criteria)),"EF search differs from procedure paging/filtering");
    var otherRoutines=new EfRoutineRepository(otherDb,new RoutineRepository(otherFactory));
    Check(await otherRoutines.GetByIdAsync(id) is null,"EF exposed another owner's routine");
    Check(await new RoutineRepository(otherFactory).GetByIdAsync(id) is null,"Procedure exposed another owner's routine");
    var draft=await service.BeginAsync(new(Guid.NewGuid(),"R",id,null,null),default);
    var document=draft.Working.Deserialize<StructuralDraft>(json)!;document.Title="Acceptance changed";document.Nodes.Add(new(){Title="Second step"});
    db.ChangeTracker.Clear();draft=await service.SaveAsync(draft.Id,new(draft.Version,document),default);
    Check((await sqlRoutines.GetByIdAsync(id))!.Routine.Name==legacy!.Routine.Name,"Draft autosave altered active name");
    Check((await sqlRoutines.GetByIdAsync(id))!.RoutineItems.Count==1,"Draft autosave altered active structure");
    var oldVersion=draft.Version;document.Title="Acceptance final";db.ChangeTracker.Clear();draft=await service.SaveAsync(draft.Id,new(draft.Version,document),default);
    try{db.ChangeTracker.Clear();await service.SaveAsync(draft.Id,new(oldVersion,document),default);throw new Exception("Stale draft update succeeded");}catch(PlannerDataException e)when(e.Error==PlannerDataError.StaleState){checks++;}
    db.ChangeTracker.Clear();var result=await service.PublishAsync(draft.Id,draft.Version,default);
    var after=await sqlRoutines.GetByIdAsync(id);
    Check(result.State=="Committed"&&after!.Routine.Name==document.Title&&after.RoutineItems.Count==2,"Atomic publish did not persist the complete definition");
    Check(after!.RoutineItems[0].RoutineItemId==legacy.RoutineItems[0].RoutineItemId,"Unchanged placement lost identity");
    Check((await service.PublishAsync(draft.Id,draft.Version,default)).ResultId==result.ResultId,"Publish retry created another definition");
    var calendar=await entryService.ContextAsync(default);
    var upcoming=calendar.Today.AddDays(1);
    var next=upcoming.AddDays(1);
    var pending=await service.BeginAsync(new(Guid.NewGuid(),"E",null,"S","Scheduled acceptance"),default);
    var scheduled=pending.Working.Deserialize<StructuralDraft>(json)!;
    scheduled.Schedule=new AssignmentSchedule {Dates=[new(upcoming,Time:"09:10",OverrideTime:true),new(next)]};
    db.ChangeTracker.Clear();
    pending=await service.SaveAsync(pending.Id,new(pending.Version,scheduled),default);
    Check(!(await entries.GetAsync(null)).Entries.Any(e=>e.Title==scheduled.Title),"Draft schedule leaked before Save changes");
    var completed=await service.PublishAsync(pending.Id,pending.Version,default);
    var entry=(await entries.GetAsync(completed.ResultId)).Entries.Single();
    Check(entry.Type=="T"&&entry.Dates.Count==2&&entry.Dates[0].Time=="09:10","Multi-date single to-do did not publish with its explicit clock");
    var feature=new PlanFeatureService(plans,entries,TimeProvider.System);
    var removableId=await sqlRoutines.CreateAsync("Remove from draft", "Regular");
    var removable=(await sqlRoutines.GetByIdAsync(removableId))!;
    var removalDraft=await service.BeginAsync(new(Guid.NewGuid(),"R",removableId,null,null),default);
    var removalVersion=removalDraft.Version;
    var removalDocument=removalDraft.Working.Deserialize<StructuralDraft>(json)!;
    removalDocument.Title="Pending rename";
    db.ChangeTracker.Clear();
    removalDraft=await service.SaveAsync(removalDraft.Id,new(removalVersion,removalDocument),default);
    try {
        await feature.RetireAsync(new("R",removableId,removable.Version,DraftId:removalDraft.Id,DraftVersion:removalVersion),default);
        throw new Exception("Removing a routine accepted a stale draft version");
    } catch (PlannerDataException error) when (error.Error==PlannerDataError.StaleState) { checks++; }
    Check(await sqlRoutines.GetByIdAsync(removableId) is not null,"A rejected retirement removed the routine");
    await feature.RetireAsync(new("R",removableId,removable.Version,DraftId:removalDraft.Id,DraftVersion:removalDraft.Version),default);
    db.ChangeTracker.Clear();
    Check(await sqlRoutines.GetByIdAsync(removableId) is null && (await service.GetAsync(removalDraft.Id,default)).State=="Discarded",
        "Removing the routine did not close its draft in the same operation");
    var updated=new AssignmentSchedule {OnlyOccurrence=upcoming,EffectiveFrom=upcoming,Dates=[new(upcoming,Time:"11:30",OverrideTime:true)]};
    await feature.SaveAssignmentAsync(new("E",entry.Id,entry.Version,calendar.CalendarVersion,updated),default);
    entry=(await entries.GetAsync(entry.Id)).Entries.Single();
    Check(entry.Dates.Count==2&&entry.Dates[0].Time=="11:30"&&entry.Dates[1].Date==next,"Occurrence-only save overwrote an unrelated link");
    Check((await service.PublishAsync(pending.Id,pending.Version,default)).ResultId==entry.Id,"Combined schedule publish duplicated its receipt");

    var calendarVersion=Convert.FromBase64String(calendar.CalendarVersion);
    var checkedItem=Guid.NewGuid();
    var otherItem=Guid.NewGuid();
    var listId=await entries.SaveAsync(null,Guid.NewGuid(),null,calendarVersion,new EntryDefinition{
        Type="R",Title="Shopping checklist",IsRecurring=true,Items=[new(checkedItem,"Milk"),new(otherItem,"Bread")]
    });
    var list=(await entries.GetAsync(listId)).Entries.Single();
    await entries.ActionAsync(listId,new("Complete",Convert.FromBase64String(list.Version),calendarVersion,null,null,null));
    list=(await entries.GetAsync(listId)).Entries.Single();
    Check(list.CompletedAtUtc.HasValue&&list.Items.All(i=>i.IsChecked),"Fixture list did not start completed");
    var placed=await feature.SaveAssignmentAsync(new("E",listId,list.Version,calendar.CalendarVersion,new(){Dates=[new(upcoming)]}),default);
    var activeList=await entryService.GetAsync(listId,upcoming,false,default);
    Check(placed.GetProperty("date").GetString()==upcoming.ToString("yyyy-MM-dd")&&!activeList.IsLocked
        &&activeList.Entry.CompletedAtUtc is null&&activeList.Items.All(i=>!i.IsChecked),"Scheduling a reusable list did not open an unchecked occurrence");

    var oneOffId=await entries.SaveAsync(null,Guid.NewGuid(),null,calendarVersion,new EntryDefinition{
        Type="O",Title="One-off shopping",Date=calendar.Today,IsScheduled=true,Items=[new(Guid.NewGuid(),"Tea")]
    });
    var oneOff=(await entries.GetAsync(oneOffId)).Entries.Single();
    await entries.ActionAsync(oneOffId,new("Complete",Convert.FromBase64String(oneOff.Version),calendarVersion,calendar.Today,null,null));
    oneOff=(await entries.GetAsync(oneOffId)).Entries.Single();
    await feature.SaveAssignmentAsync(new("E",oneOffId,oneOff.Version,calendar.CalendarVersion,new(){Dates=[new(upcoming)]}),default);
    var retained=await entryService.GetAsync(oneOffId,calendar.Today,false,default);
    var repeat=await entryService.GetAsync(oneOffId,upcoming,false,default);
    Check(retained.IsLocked&&retained.Items.All(i=>i.IsChecked)&&!repeat.IsLocked&&repeat.Items.All(i=>!i.IsChecked),
        "Scheduling a completed one-off overwrote the earlier checklist or carried its checks into the new date");

    var permanentId=await entries.SaveAsync(null,Guid.NewGuid(),null,calendarVersion,new EntryDefinition{
        Type="P",Title="Permanent shopping",Items=[new(Guid.NewGuid(),"Coffee")]
    });
    var permanent=(await entries.GetAsync(permanentId)).Entries.Single();
    await entries.ActionAsync(permanentId,new("Check",Convert.FromBase64String(permanent.Version),calendarVersion,null,permanent.Items.Single().Id,true));
    permanent=(await entries.GetAsync(permanentId)).Entries.Single();
    await feature.SaveAssignmentAsync(new("E",permanentId,permanent.Version,calendar.CalendarVersion,new(){Dates=[new(upcoming)]}),default);
    Check((await entries.GetAsync(permanentId)).Entries.Single().Items.Single().IsChecked,"A permanent-list reminder reset the shared checklist");
    db.ChangeTracker.Clear();var cancel=await service.BeginAsync(new(Guid.NewGuid(),"R",id,null,null),default);var cancelDoc=cancel.Working.Deserialize<StructuralDraft>(json)!;cancelDoc.Nodes.Clear();
    db.ChangeTracker.Clear();cancel=await service.SaveAsync(cancel.Id,new(cancel.Version,cancelDoc),default);db.ChangeTracker.Clear();await service.DiscardAsync(cancel.Id,cancel.Version,default);
    Check((await sqlRoutines.GetByIdAsync(id))!.RoutineItems.Count==2,"Discard changed active structure");

    // Bypass business validation deliberately to fail after the SQL publisher has inserted a new
    // routine and its first supporting step. The entire transaction must roll back, retaining draft.
    var failedId=Guid.NewGuid();var incomplete=new StructuralDraft{Title="Rollback "+failedId.ToString("N"),Nodes=[new(){Title="Valid first"},new(){Title=""}]};
    var raw=await publisher.RunAsync("Begin",failedId,"R",null,null,Encode(incomplete),Encode(incomplete),null,null,null,null,default);
    var stepCount=Convert.ToInt32(await Scalar(factory,"SELECT COUNT(*) FROM Planning.Steps"));
    var payload=Encode(new {title=incomplete.Title,type="Regular",rootStart=(int?)null,nodes=StructuralDraftService.Flatten(incomplete),oldNodes=Array.Empty<FlatDraftNode>(),references=Array.Empty<object>(),copies=Array.Empty<object>()});
    try{await publisher.RunAsync("Commit",failedId,null,null,raw.Version,null,null,null,null,null,payload,default);throw new Exception("Invalid SQL publish succeeded");}catch(PlannerDataException){checks++;}
    Check((await service.GetAsync(failedId,default)).State=="Open","Failed publish lost recoverable draft");
    Check((await sqlRoutines.SearchAsync(new(incomplete.Title,null,1,10))).TotalCount==0,"Failed publish leaked a new definition");
    Check(Convert.ToInt32(await Scalar(factory,"SELECT COUNT(*) FROM Planning.Steps"))==stepCount,"Failed publish leaked supporting steps");
    var foreignDrafts=new EfEditorDraftRepository(otherDb,new EditorDraftRepository(otherFactory));
    try{await foreignDrafts.RunAsync("Read",draft.Id,null,null,null,null,null,null,null,null,null,default);throw new Exception("Foreign draft exposed");}catch(PlannerDataException e)when(e.Error==PlannerDataError.NotFound){checks++;}
    await Denied(factory,"SELECT COUNT(*) FROM Planning.HabitBooks");
    await Denied(factory,"UPDATE Planning.Routines SET Name=N'Bypass'");
    await Denied(factory,"UPDATE Planning.EditorDrafts SET Original=N'{}'");
    await Denied(factory,$"INSERT Planning.EditorDrafts(Id,OwnerId,Kind,Original,Working) VALUES(NEWID(),'{other.Id}','R',N'{{}}',N'{{}}')");
    for(var pass=0;pass<8;pass++){
        Check(Convert.ToInt32(await Scalar(factory,"SELECT COUNT(*) FROM Planning.Routines"))==1,"First owner scope changed after pooled reuse");
        Check(Convert.ToInt32(await Scalar(otherFactory,"SELECT COUNT(*) FROM Planning.Routines"))==0,"Second owner inherited pooled connection ownership");
        Check(await db.Routines.CountAsync()==1&&await otherDb.Routines.CountAsync()==0,"EF owner scopes changed after pooled reuse");
        Check(await db.Database.SqlQuery<Guid>($"SELECT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) AS Value").SingleAsync()==owner.Id,"EF did not restamp its pooled connection");
        Check(otherDb.Routines.Count()==0,"Synchronous EF queries inherited another owner");
    }
    Console.WriteLine($"{checks} persisted EF/procedure, restricted-role, owner, concurrency, rollback and retry checks passed.");
}finally{
    await db.DisposeAsync();await otherDb.DisposeAsync();SqlConnection.ClearAllPools();
    if(created)await Admin($"ALTER ROLE [PlannerApplication] DROP MEMBER [{principal}]; DROP USER [{principal}];");
}
sealed record Owner(Guid Id):IPlannerOwner;
sealed class ActorConnections(string connection,Owner owner):IPlannerConnectionFactory {
    public async Task<SqlConnection> OpenConnectionAsync(CancellationToken token=default){
        var c=await new PlannerConnectionFactory(connection,owner).OpenConnectionAsync(token);
        try{await using var command=new SqlCommand("EXECUTE AS USER=N'PlannerApprovedChangesAcceptance';",c);await command.ExecuteNonQueryAsync(token);return c;}catch{await c.DisposeAsync();throw;}
    }
}
sealed class ActorRole:DbConnectionInterceptor {
    public override void ConnectionOpened(DbConnection c,ConnectionEndEventData data){
        using var command=c.CreateCommand();command.CommandText="EXECUTE AS USER=N'PlannerApprovedChangesAcceptance';";command.ExecuteNonQuery();
    }
    public override async Task ConnectionOpenedAsync(DbConnection c,ConnectionEndEventData data,CancellationToken token=default){
        await using var command=c.CreateCommand();command.CommandText="EXECUTE AS USER=N'PlannerApprovedChangesAcceptance';";await command.ExecuteNonQueryAsync(token);
    }
}
