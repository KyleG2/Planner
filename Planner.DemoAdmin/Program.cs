// Explicit public-demo administration. This does not share the private deployment tool's
// database defaults, fixed private login names, schema counts or enabled-account requirement.
using System.Data;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Planner.Identity;
using Planner.Identity.Demos;

try { await Run(args); }
catch (Exception error)
{
    Console.Error.WriteLine(error is SqlException sql
        ? $"Demo database operation failed (SQL {sql.Number}). No credentials have been printed."
        : error is InvalidOperationException or ArgumentException ? error.Message : "Demo operation failed. Inspect the separate demo configuration and services.");
    Environment.ExitCode=1;
}

static async Task Run(string[] args)
{
    if(args.Length!=1||args[0] is "help" or "--help")
    { Console.WriteLine("Planner.DemoAdmin create | init-identity | provision | check | runtime-check | migrate-plans\nSet PLANNER_DATABASE explicitly to *_Demo or *_DemoTest and PLANNER_ADMIN_CONNECTION. Provision/runtime-check also need PLANNER_DEMO_WEB_PASSWORD and PLANNER_DEMO_API_PASSWORD.");return; }
    var action=args[0];
    if(action is not ("create" or "init-identity" or "provision" or "check" or "runtime-check" or "migrate-plans"))throw new InvalidOperationException("Unknown demo action.");
    var database=Environment.GetEnvironmentVariable("PLANNER_DATABASE")??"";
    if(!Regex.IsMatch(database,"^[A-Za-z][A-Za-z0-9_]{0,53}_Demo(?:Test)?$")||!DemoOptions.IsDemoDatabase(database))
        throw new InvalidOperationException("Choose an explicit dedicated database ending in _Demo or _DemoTest.");
    var raw=Environment.GetEnvironmentVariable("PLANNER_ADMIN_CONNECTION")??throw new InvalidOperationException("Set PLANNER_ADMIN_CONNECTION using the private demo administrator configuration.");
    var admin=new SqlConnectionStringBuilder(raw){InitialCatalog="master",Pooling=false};
    if(!admin.IntegratedSecurity&&(admin.TrustServerCertificate||admin.Encrypt==SqlConnectionEncryptOption.Optional))
        throw new InvalidOperationException("Administrator SQL connections must validate TLS.");
    await using var connection=new SqlConnection(admin.ConnectionString);await connection.OpenAsync();
    if(Convert.ToInt32(await Scalar(connection,"SELECT CONVERT(INT,SERVERPROPERTY('ProductMajorVersion'))"))<17)
        throw new InvalidOperationException("This SQL 170 schema requires SQL Server 2025 (17.x) or newer. Do not upgrade the existing server automatically.");
    if(action=="create")
    {
        if(await Scalar(connection,"SELECT DB_ID(@name)",("@name",database)) is not DBNull)
            throw new InvalidOperationException("The target database already exists. Create never replaces or restores a database.");
        await Execute(connection,$"CREATE DATABASE [{database}]");
    }
    else
    {
        await connection.ChangeDatabaseAsync(database);
        if(action=="init-identity")
        {
            if(await Scalar(connection,"SELECT OBJECT_ID(N'PlanningInternal.DemoSessions')") is DBNull)
                throw new InvalidOperationException("Publish the separate demo schema before initializing Identity.");
            if(await Scalar(connection,"SELECT OBJECT_ID(N'Identity.AspNetUsers')") is DBNull)
            {
                var dbOptions=new DbContextOptionsBuilder<PlannerIdentityDbContext>().UseSqlServer(new SqlConnectionStringBuilder(admin.ConnectionString){InitialCatalog=database}.ConnectionString).Options;
                await using var identity=new PlannerIdentityDbContext(dbOptions);
                await using var tx=(SqlTransaction)await connection.BeginTransactionAsync();
                foreach(var batch in Regex.Split(identity.Database.GenerateCreateScript(),@"^\s*GO\s*$",RegexOptions.Multiline))
                    if(!string.IsNullOrWhiteSpace(batch)){using var cmd=new SqlCommand(batch,connection,tx);await cmd.ExecuteNonQueryAsync();}
                await tx.CommitAsync();
            }
        }
        else
        {
            await CheckSchema(connection);
            if(action=="migrate-plans")
            {
                var file=Path.Combine(AppContext.BaseDirectory,"..","ops","plan-management.sql");
                var bytes=await File.ReadAllBytesAsync(file);
                if(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes))!="70a386fe6c777731611b862fa8b7bbea9a1102ea7d32f597feb00e4b67e2a2f6")
                    throw new InvalidOperationException("Unexpected plan migration.");
                await using var tx=(SqlTransaction)await connection.BeginTransactionAsync();
                foreach(var batch in Regex.Split(System.Text.Encoding.UTF8.GetString(bytes),@"^\s*GO\s*$",RegexOptions.Multiline))
                {
                    if(string.IsNullOrWhiteSpace(batch))continue;
                    using var cmd=new SqlCommand(batch,connection,tx){CommandTimeout=300};
                    await cmd.ExecuteNonQueryAsync();
                }
                await tx.CommitAsync();
            }
            if(action=="provision")await Provision(connection);
            if(action=="runtime-check")await RuntimeCheck(admin,database);
        }
    }
    Console.WriteLine($"Demo {action} completed for {database}.");
}

static async Task CheckSchema(SqlConnection connection)
{
    await Execute(connection,"""
        IF OBJECT_ID(N'PlanningInternal.DemoSessions',N'U') IS NULL
           OR OBJECT_ID(N'Planning.StartDemo',N'P') IS NULL
           OR OBJECT_ID(N'Planning.CleanupDemo',N'P') IS NULL
           OR OBJECT_ID(N'PlanningInternal.DemoSession',N'P') IS NULL
           OR OBJECT_ID(N'PlanningInternal.SeedDemoOwner',N'P') IS NULL
           OR OBJECT_ID(N'Identity.AspNetUsers',N'U') IS NULL
           OR DATABASE_PRINCIPAL_ID(N'PlannerApplication') IS NULL
            THROW 51800,'The current demo schema and empty Identity tables are required.',1;
        IF EXISTS(SELECT 1 FROM [Identity].AspNetUsers)
            THROW 51800,'A public demo database must not contain normal accounts.',1;
        IF (SELECT COUNT(*) FROM sys.tables t JOIN sys.columns c ON c.object_id=t.object_id
            WHERE SCHEMA_NAME(t.schema_id)=N'Planning' AND c.name=N'OwnerId')<>32
            THROW 51800,'The current demo schema must protect all 32 owned tables.',1;
        IF EXISTS(
            SELECT 1 FROM sys.tables t JOIN sys.columns c ON c.object_id=t.object_id
            CROSS JOIN (VALUES(0,0),(1,1),(1,2)) required(kind,operation)
            WHERE SCHEMA_NAME(t.schema_id)=N'Planning' AND c.name=N'OwnerId'
            AND NOT EXISTS(SELECT 1 FROM sys.security_predicates p JOIN sys.security_policies policy
                ON policy.object_id=p.object_id WHERE p.target_object_id=t.object_id AND policy.is_enabled=1
                AND p.predicate_type=required.kind AND (required.kind=0 OR p.operation=required.operation)
                AND p.predicate_definition LIKE N'%OwnerPredicate%'))
            THROW 51800,'Every owned table needs enabled owner filter and insert/update block predicates.',1;
        IF OBJECT_DEFINITION(OBJECT_ID(N'PlanningInternal.OwnerPredicate')) NOT LIKE N'%DemoSessions%'
            THROW 51800,'SQL must enforce demo revocation and expiry.',1;
        """);
}

static string Password(bool api)
{
    var value=Environment.GetEnvironmentVariable(api?"PLANNER_DEMO_API_PASSWORD":"PLANNER_DEMO_WEB_PASSWORD")??"";
    if(value.Length is <24 or >128)throw new InvalidOperationException("Set separate 24-128 character demo runtime passwords.");
    return value;
}

static async Task Provision(SqlConnection connection)
{
    var passwords=new[]{Password(false),Password(true)};
    if(passwords[0]==passwords[1])throw new InvalidOperationException("Demo runtime passwords must differ.");
    // Preflight both names before creating either login. Existing names require investigation,
    // rather than adopting a server principal that might already access another database.
    foreach(var name in new[]{"PlannerDemoWeb","PlannerDemoApi"})
        if(await Scalar(connection,"SELECT SUSER_ID(@name)",("@name",name)) is not DBNull)
            throw new InvalidOperationException("A demo login already exists. Inspect it before resuming initial provisioning; existing credentials are never adopted or changed automatically.");
    foreach(var (name,api) in new[]{("PlannerDemoWeb",false),("PlannerDemoApi",true)})
    {
        var literal="N'"+passwords[api?1:0].Replace("'","''")+"'";
        await Execute(connection,$"CREATE LOGIN [{name}] WITH PASSWORD={literal},CHECK_POLICY=ON; CREATE USER [{name}] FOR LOGIN [{name}];");
        await Execute(connection,$"DENY SELECT,INSERT,UPDATE,DELETE ON OBJECT::PlanningInternal.DemoSessions TO [{name}];");
        if(api)await Execute(connection,$"ALTER ROLE PlannerApplication ADD MEMBER [{name}];");
        else await Execute(connection,$"GRANT EXECUTE ON OBJECT::PlanningInternal.DemoSession TO [{name}]; DENY SELECT,INSERT,UPDATE,DELETE ON SCHEMA::Planning TO [{name}];");
    }
}

static async Task RuntimeCheck(SqlConnectionStringBuilder admin,string database)
{
    var connections=new List<string>();
    foreach(var (name,api) in new[]{("PlannerDemoWeb",false),("PlannerDemoApi",true)})
    {
        var text=new SqlConnectionStringBuilder(admin.ConnectionString){InitialCatalog=database,IntegratedSecurity=false,UserID=name,Password=Password(api),Pooling=false}.ConnectionString;
        connections.Add(text);await using var runtime=new SqlConnection(text);await runtime.OpenAsync();
        if(Convert.ToInt32(await Scalar(runtime,"SELECT IS_SRVROLEMEMBER('sysadmin')+IS_MEMBER('db_owner')"))!=0)
            throw new InvalidOperationException("Demo runtime logins must not have administrator rights.");
        if(Convert.ToInt32(await Scalar(runtime,"SELECT COALESCE(HAS_PERMS_BY_NAME(N'PlanningInternal.DemoSessions',N'OBJECT',N'SELECT'),0)"))!=0)
            throw new InvalidOperationException("Demo runtime logins must not read the session registry.");
        if(api)
        {
            if(Convert.ToInt32(await Scalar(runtime,"SELECT COUNT(*) FROM Planning.Routines"))!=0)
                throw new InvalidOperationException("No owner context must expose no planning rows.");
        }
        else
        {
            try { await Scalar(runtime,"SELECT COUNT(*) FROM Planning.Routines");throw new InvalidOperationException("The website must not read planning rows directly."); }
            catch(SqlException e)when(e.Number==229){}
        }
    }
    DemoSessionStore Store(string text)=>new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"ConnectionStrings:PlannerDb",text}}).Build(),new DemoOptions{Enabled=true},TimeProvider.System);
    var web=Store(connections[0]);var apiStore=Store(connections[1]);var session=await apiStore.StartAsync(Guid.NewGuid(),default);
    try
    {
        if(await web.ReadAsync(session.Id,session.OwnerId,false,default)is null||await web.ReadAsync(session.Id,Guid.NewGuid(),false,default)is not null)
            throw new InvalidOperationException("Website validation failed the session/owner boundary.");
    }
    finally{await apiStore.EndAsync(session.Id,session.OwnerId,default);}
    if(await web.ReadAsync(session.Id,session.OwnerId,false,default)is not null)
        throw new InvalidOperationException("Ended sessions must be rejected by the website.");
    while(await apiStore.CleanupOneAsync(default)){}
}

static async Task<object?> Scalar(SqlConnection connection,string sql,params (string Name,object Value)[] parameters)
{
    using var command=new SqlCommand(sql,connection){CommandTimeout=120};
    foreach(var p in parameters)command.Parameters.AddWithValue(p.Name,p.Value);
    return await command.ExecuteScalarAsync();
}
static async Task Execute(SqlConnection connection,string sql)
{
    using var command=new SqlCommand(sql,connection){CommandTimeout=300};await command.ExecuteNonQueryAsync();
}
