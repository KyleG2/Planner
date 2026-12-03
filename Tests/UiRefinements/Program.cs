// Tests/UiRefinements/Program.cs
// HTTP integration harness for notebook/UI refinements. Requires its configured test hosts, login
// and a disposable upgraded database.

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Planner.Identity;

// This fixture is deliberately restricted to the established disposable database.
const string connection = "Server=(localdb)\\PlannerEditorValidation;Database=PlannerAccountsTests;Integrated Security=True;Encrypt=True;TrustServerCertificate=True";
var services = new ServiceCollection(); services.AddLogging();
services.AddDbContext<PlannerIdentityDbContext>(o => o.UseSqlServer(connection));
services.AddIdentityCore<PlannerUser>().AddEntityFrameworkStores<PlannerIdentityDbContext>();
await using var provider = services.BuildServiceProvider();
var user = new PlannerUser { Id = Guid.NewGuid(), UserName = "ui-review-" + Guid.NewGuid().ToString("N")[..8] };
var password = "UiReview-only-" + Guid.NewGuid().ToString("N");
var result = await provider.GetRequiredService<UserManager<PlannerUser>>().CreateAsync(user, password);
if (!result.Succeeded) throw new Exception("Could not create disposable UI test account.");
await using var sql = new SqlConnection(connection); await sql.OpenAsync();
using var command = sql.CreateCommand();
command.CommandText = "EXEC PlanningInternal.ProvisionOwner @Owner,0; EXEC sys.sp_set_session_context @key=N'PlannerOwnerId',@value=@Owner; DECLARE @Exercise INT,@Routine INT; EXEC Planning.CreateExercise N'Bench press',@Exercise OUTPUT; INSERT Planning.Routines(Name,TypeId) SELECT N'A deliberately long gym routine title for truncation',Id FROM Planning.RoutineTypes WHERE Code=N'Gym'; SET @Routine=CONVERT(INT,SCOPE_IDENTITY()); INSERT Planning.GymRoutineItems(RoutineId,ExerciseId,Position,Weight,Sets,RestAfterSets) VALUES(@Routine,@Exercise,1,20,3,90); SELECT @Routine;";
command.Parameters.AddWithValue("@Owner", user.Id);
var routine = Convert.ToInt32(await command.ExecuteScalarAsync());
using var client = new HttpClient(new HttpClientHandler { CookieContainer = new(), AllowAutoRedirect = false }) { BaseAddress = new("http://localhost:5038") };
var html = await client.GetStringAsync("/Account/Login");
// Extracts the antiforgery form token from the rendered test page.
string Token(string page) => WebUtility.HtmlDecode(Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
var login = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string,string> { ["Username"]=user.UserName!,["Password"]=password,["__RequestVerificationToken"]=Token(html) }));
if (login.StatusCode != HttpStatusCode.Redirect) throw new Exception("Disposable account sign-in failed.");
client.DefaultRequestHeaders.Add("RequestVerificationToken", Token(await client.GetStringAsync("/Routines/Create")));
// Submits an authenticated JSON write with an antiforgery token and returns the acknowledged
// response.
async Task<JsonElement> Post(string path, object body) { var response=await client.PostAsJsonAsync(path,body); response.EnsureSuccessStatusCode(); return (await response.Content.ReadFromJsonAsync<JsonElement>()).Clone(); }
var created = await Post("/Workouts/Start", new { creationToken=Guid.NewGuid(),timeZoneId="Europe/London",sourceRoutineId=routine });
var workout = created.GetProperty("id").GetInt32();
var data=await client.GetFromJsonAsync<JsonElement>($"/Workouts/Data/{workout}");
if(data.GetProperty("items")[0].GetProperty("restSeconds").GetInt32()!=90) throw new Exception("Rest did not reach the MVC client.");
var workoutItem=data.GetProperty("items")[0];
await Post($"/Workouts/Save/{workout}",new { expectedVersion=data.GetProperty("header").GetProperty("version").GetString(),title=data.GetProperty("header").GetProperty("title").GetString(),linkedRoutineId=routine,startedTime=data.GetProperty("startedTime").GetString(),finalize=false,items=new[] { new { id=workoutItem.GetProperty("id").GetGuid(),exerciseId=workoutItem.GetProperty("exerciseId").GetInt32(),allowDropsets=false,restSeconds=125,sets=new[] { new { reps=8,weight=20 } } } } });
var saved=await client.GetFromJsonAsync<JsonElement>($"/Workouts/Data/{workout}");
if(saved.GetProperty("items")[0].GetProperty("restSeconds").GetInt32()!=125 || saved.GetProperty("items")[0].GetProperty("sets")[0].GetProperty("reps").GetInt32()!=8) throw new Exception("MVC autosave did not preserve rest and reps together.");
var workoutHtml=await client.GetStringAsync($"/Workouts/Log/{workout}");
if(!workoutHtml.Contains("/Workouts/Log?kind=cardio") || workoutHtml.Contains($"/Workouts/Log/{workout}?kind=cardio")) throw new Exception("Workout switch retained the current log ID.");
var cardioSwitch=await client.GetAsync("/Workouts/Previous?kind=cardio");
if(cardioSwitch.StatusCode!=HttpStatusCode.Redirect || cardioSwitch.Headers.Location?.ToString()!="/Cardio/Previous") throw new Exception("Cardio search switch failed.");
if((await client.GetAsync("/Workouts/Previous")).StatusCode!=HttpStatusCode.Redirect) throw new Exception("Workout type preference was not carried between pages.");
(await client.GetAsync("/Workouts/Previous?kind=strength")).EnsureSuccessStatusCode();
var definitions=new[] { new { id=Guid.NewGuid(),title="Exercise",kind="success",match="all",dependencies=Array.Empty<object>() }, new { id=Guid.NewGuid(),title="Bedtime",kind="time",match="all",dependencies=Array.Empty<object>() }, new { id=Guid.NewGuid(),title="Pages read",kind="number",match="all",dependencies=Array.Empty<object>() } };
var template=await Post("/Habits/Save",new { id=Guid.NewGuid(),title="A deliberately long habit template title for truncation",timeZoneId="Europe/London",definitions });
var month=new DateOnly(DateTime.Today.Year,DateTime.Today.Month,1);
await Post("/Habits/Save",new { id=Guid.NewGuid(),month,title="Monthly habits",timeZoneId="Europe/London",definitions });
foreach(var path in new[]{"/","/Schedule","/Schedule/Day?date="+DateTime.Today.ToString("yyyy-MM-dd"),"/Routines/Search","/Todos/Create?type=R","/Workouts/Previous","/Cardio/Previous","/Habits/Log"}) {
    var response=await client.GetAsync(path); response.EnsureSuccessStatusCode();
}
var directory=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../Tests/artifacts")); Directory.CreateDirectory(directory);
await File.WriteAllTextAsync(Path.Combine(directory,"ui-fixture.json"),JsonSerializer.Serialize(new { username=user.UserName,password,workout,routine,template=template.GetProperty("book").GetProperty("id") }));
Console.WriteLine("PASS: isolated sign-in, rest copying and autosave, workout type navigation/persistence, habit fixtures and changed MVC pages. Browser fixture written to ignored test artifacts.");
