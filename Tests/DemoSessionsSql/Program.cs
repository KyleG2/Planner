// Opt-in SQL acceptance on a fresh database named *_DemoTest, published from this source. Never
// point this at personal data. Synthetic fixture rows/tombstones remain available for inspection.
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Planner.Identity.Demos;

var text=Environment.GetEnvironmentVariable("PLANNER_DEMO_TEST_CONNECTION")
    ?? throw new InvalidOperationException("Set PLANNER_DEMO_TEST_CONNECTION to a fresh *_DemoTest database.");
var settings=new SqlConnectionStringBuilder(text);
if(!settings.InitialCatalog.EndsWith("_DemoTest",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Only *_DemoTest is allowed.");
var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"ConnectionStrings:PlannerDb",text}}).Build();
var options=new DemoOptions{Enabled=true};var store=new DemoSessionStore(config,options,TimeProvider.System);var checks=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
async Task<object?> Admin(string sql,params (string Name,object Value)[] parameters){await using var c=new SqlConnection(text);await c.OpenAsync();await using var command=new SqlCommand(sql,c);foreach(var p in parameters)command.Parameters.AddWithValue(p.Name,p.Value);return await command.ExecuteScalarAsync();}
if(Convert.ToInt32(await Admin("SELECT COUNT(*) FROM PlanningInternal.DemoSessions WHERE State<>'Purged'"))!=0)
    throw new InvalidOperationException("Use a fresh *_DemoTest database with no unpurged visitor fixtures.");
var intent=Guid.NewGuid();
// Competing requests on separate connections must provision only one owner and seed.
var attempts=await Task.WhenAll(store.StartAsync(intent,default),store.StartAsync(intent,default));var first=attempts[0];
Check(attempts[1].Id==first.Id&&attempts[1].OwnerId==first.OwnerId,"concurrent provisioning is idempotent");
var second=await store.StartAsync(Guid.NewGuid(),default);Check(first.OwnerId!=second.OwnerId,"visitors have distinct owners");
Check(await store.ReadAsync(first.Id,second.OwnerId,true,default)is null,"mismatched owner cannot read/touch a session");
var before=await store.ReadAsync(first.Id,first.OwnerId,false,default);await store.ReadAsync(first.Id,first.OwnerId,false,default);
Check((await store.ReadAsync(first.Id,first.OwnerId,false,default))!.LastActiveAtUtc==before!.LastActiveAtUtc,"polling does not touch activity");
options.MaximumSessions=2;
await Admin("EXEC PlanningInternal.SetDemoContext @owner; UPDATE Planning.Routines SET Name=N'Edited during demo' WHERE Name=N'Morning reset';",("@owner",first.OwnerId));
await Admin("IF OBJECT_ID(N'Planning.DemoAcceptanceSeedFailure',N'TR') IS NOT NULL THROW 51800,'Remove the old acceptance trigger first.',1; EXEC(N'CREATE TRIGGER Planning.DemoAcceptanceSeedFailure ON Planning.HabitBooks AFTER INSERT AS BEGIN THROW 51891,''Synthetic seed failure'',1; END');");
var restartIntent=Guid.NewGuid();
try{
    try{await store.RestartAsync(restartIntent,first.Id,first.OwnerId,default);throw new Exception("Synthetic failed seed committed");}
    catch(SqlException e)when(e.Number==51891){checks++;}
    Check(await store.ReadAsync(first.Id,first.OwnerId,false,default)is not null,"failed restart preserves previous session");
    Check(Convert.ToInt32(await Admin("EXEC PlanningInternal.SetDemoContext @owner; SELECT COUNT(*) FROM Planning.Routines WHERE Name=N'Edited during demo';",("@owner",first.OwnerId)))==1,"failed restart preserves edited content");
    Check(Convert.ToInt32(await Admin("SELECT COUNT(*) FROM PlanningInternal.DemoSessions WHERE State<>'Purged'"))==2,"failed seed leaves no partial session at capacity");
}finally{await Admin("DROP TRIGGER Planning.DemoAcceptanceSeedFailure;");}
var previous=first;first=await store.RestartAsync(restartIntent,previous.Id,previous.OwnerId,default);
Check(first.OwnerId!=previous.OwnerId&&await store.ReadAsync(previous.Id,previous.OwnerId,false,default)is null,"restart replaces and revokes the previous owner");
Check((await store.RestartAsync(restartIntent,previous.Id,previous.OwnerId,default)).Id==first.Id,"ambiguous restart retry recovers the same replacement");
Check(Convert.ToInt32(await Admin("SELECT COUNT(*) FROM PlanningInternal.DemoSessions WHERE State<>'Purged'"))==2,"restart works at capacity without accumulating unpurged planners");
options.MaximumSessions=20;
var normalOwner=Guid.NewGuid();
await Admin("EXEC PlanningInternal.ProvisionOwner @owner; EXEC PlanningInternal.SetDemoContext @owner; INSERT Planning.Routines(Name,TypeId) SELECT N'Normal owner sentinel',Id FROM Planning.RoutineTypes WHERE Code=N'Regular';",("@owner",normalOwner));
// RLS filters the same underlying tables even when the caller has database-owner permissions.
var ownCount=Convert.ToInt32(await Admin("EXEC PlanningInternal.SetDemoContext @owner; SELECT COUNT(*) FROM Planning.Routines;",("@owner",first.OwnerId)));
Check(ownCount==5,"seed contains five reusable routines");
Check(Convert.ToInt32(await Admin("EXEC PlanningInternal.SetDemoContext @owner; SELECT COUNT(*) FROM Planning.PlannerEntries;",("@owner",first.OwnerId)))==9,"seed contains dated, recurring and permanent planning examples");
Check(Convert.ToInt32(await Admin("EXEC PlanningInternal.SetDemoContext @owner; SELECT COUNT(*) FROM Planning.Workouts;",("@owner",first.OwnerId)))==3,"seed contains three completed strength sessions");
Check(Convert.ToInt32(await Admin("EXEC PlanningInternal.SetDemoContext @owner; SELECT COUNT(*) FROM Planning.CardioSessions;",("@owner",first.OwnerId)))==2,"seed contains cardio history");
Check(Convert.ToInt32(await Admin("EXEC PlanningInternal.SetDemoContext @owner; SELECT COUNT(*) FROM Planning.HabitBooks;",("@owner",first.OwnerId)))==2,"seed contains independent current and previous months");
var otherVisible=Convert.ToInt32(await Admin("EXEC PlanningInternal.SetDemoContext @owner; SELECT COUNT(*) FROM Planning.Routines WHERE Name=N'Normal owner sentinel';",("@owner",first.OwnerId)));
Check(otherVisible==0,"RLS hides another owner's data");
await store.EndAsync(first.Id,first.OwnerId,default);Check(await store.ReadAsync(first.Id,first.OwnerId,true,default)is null,"ended session cannot be revived");
await store.EndAsync(first.Id,first.OwnerId,default);checks++;
await Admin("IF OBJECT_ID(N'Planning.DemoAcceptancePurgeFailure',N'TR') IS NOT NULL THROW 51800,'Remove the old acceptance trigger first.',1; EXEC(N'CREATE TRIGGER Planning.DemoAcceptancePurgeFailure ON Planning.Routines AFTER DELETE AS BEGIN THROW 51892,''Synthetic purge failure'',1; END');");
try{
    try{await store.CleanupOneAsync(default);throw new Exception("Synthetic purge unexpectedly committed");}catch(SqlException e)when(e.Number==51892){checks++;}
    Check(await store.ReadAsync(first.Id,first.OwnerId,false,default)is null,"failed cleanup never re-enables a revoked session");
    Check(Convert.ToInt32(await Admin("EXEC PlanningInternal.SetDemoContext @owner,1; SELECT COUNT(*) FROM Planning.Workouts;",("@owner",first.OwnerId)))==3,"failed cleanup rolls back earlier child deletions");
}finally{await Admin("DROP TRIGGER Planning.DemoAcceptancePurgeFailure;");}
while(await store.CleanupOneAsync(default)){}
var left=Convert.ToInt32(await Admin("EXEC PlanningInternal.SetDemoContext @owner,1; SELECT COUNT(*) FROM Planning.Routines;",("@owner",first.OwnerId)));
Check(left==0,"cleanup removes visitor routines");
// Check every owned table, so adding a future table without adding cleanup fails this harness.
var remnants=Convert.ToInt32(await Admin("""
    EXEC PlanningInternal.SetDemoContext @owner,1;
    DECLARE @sql NVARCHAR(MAX)=N'',@n INT=0;
    SELECT @sql=@sql+N'SELECT @n=@n+COUNT(*) FROM '+QUOTENAME(SCHEMA_NAME(t.schema_id))+N'.'+QUOTENAME(t.name)+N' WHERE OwnerId=@owner;'
    FROM sys.tables t JOIN sys.columns c ON c.object_id=t.object_id
    WHERE SCHEMA_NAME(t.schema_id)=N'Planning' AND c.name=N'OwnerId';
    EXEC sys.sp_executesql @sql,N'@owner UNIQUEIDENTIFIER,@n INT OUTPUT',@owner,@n OUTPUT;
    SELECT @n;
    """,("@owner",first.OwnerId)));
Check(remnants==0,"cleanup covers every owner-scoped planning table");
Check(await store.ReadAsync(second.Id,second.OwnerId,false,default)is not null,"other visitor survives cleanup");
var sentinel=Convert.ToInt32(await Admin("EXEC PlanningInternal.SetDemoContext @owner; SELECT COUNT(*) FROM Planning.Routines WHERE Name=N'Normal owner sentinel';",("@owner",normalOwner)));
Check(sentinel==1,"normal owner survives cleanup");
try{await Admin("EXEC PlanningInternal.SetDemoContext @owner; INSERT Planning.Routines(Name,TypeId) SELECT N'Late write',Id FROM Planning.RoutineTypes WHERE Code=N'Regular';",("@owner",first.OwnerId));throw new Exception("Late write succeeded");}
catch(SqlException e)when(e.Number is 33504 or 33506){checks++;}
await Admin("UPDATE PlanningInternal.DemoSessions SET LastActiveAtUtc=DATEADD(MINUTE,-31,SYSUTCDATETIME()) WHERE Id=@id;",("@id",second.Id));
Check(await store.ReadAsync(second.Id,second.OwnerId,true,default)is null,"idle timeout cannot be revived");
while(await store.CleanupOneAsync(default)){}
try{await store.StartAsync(intent,default);throw new Exception("Old token resurrected a demo");}catch(SqlException e)when(e.Number==51051){checks++;}
var absolute=await store.StartAsync(Guid.NewGuid(),default);
await Admin("UPDATE PlanningInternal.DemoSessions SET StartedAtUtc=DATEADD(HOUR,-3,SYSUTCDATETIME()),LastActiveAtUtc=SYSUTCDATETIME(),ExpiresAtUtc=DATEADD(SECOND,-1,SYSUTCDATETIME()) WHERE Id=@id;",("@id",absolute.Id));
Check(await store.ReadAsync(absolute.Id,absolute.OwnerId,true,default)is null,"absolute expiry blocks activity even with recent interaction");
while(await store.CleanupOneAsync(default)){}
// Exercise actual application-role ownership chaining and deny direct session-table access.
const string actor="DemoAcceptanceRuntime";
await Admin($"IF DATABASE_PRINCIPAL_ID(N'{actor}') IS NOT NULL THROW 51800,'Remove the previous acceptance principal first.',1; CREATE USER [{actor}] WITHOUT LOGIN; ALTER ROLE PlannerApplication ADD MEMBER [{actor}];");
try{
    await using var c=new SqlConnection(text);await c.OpenAsync();
    using(var impersonate=new SqlCommand($"EXECUTE AS USER=N'{actor}'",c))await impersonate.ExecuteNonQueryAsync();
    try{
        using(var command=new SqlCommand("EXEC Planning.StartDemo @token,@today,N'Europe/London',@sample;",c)){
            var sample=DemoSamplePlanner.Create(DateTimeOffset.UtcNow,TimeZoneInfo.FindSystemTimeZoneById("Europe/London"));
            command.Parameters.AddWithValue("@token",Guid.NewGuid());command.Parameters.AddWithValue("@today",sample.Today.ToDateTime(TimeOnly.MinValue));command.Parameters.AddWithValue("@sample",sample.ToJson());
            using var reader=await command.ExecuteReaderAsync();Check(await reader.ReadAsync(),"runtime role can seed via reviewed procedure");
        }
        try{using var command=new SqlCommand("SELECT * FROM PlanningInternal.DemoSessions",c);await command.ExecuteScalarAsync();throw new Exception("Private session table exposed");}catch(SqlException e)when(e.Number==229){checks++;}
    }finally{using var revert=new SqlCommand("REVERT",c);await revert.ExecuteNonQueryAsync();}
}finally{await Admin($"ALTER ROLE PlannerApplication DROP MEMBER [{actor}]; DROP USER [{actor}];");}
Console.WriteLine($"Passed {checks} persisted demo provisioning, ownership, expiry, cleanup and restricted-role checks.");
