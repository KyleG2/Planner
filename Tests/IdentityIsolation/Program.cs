// Tests/IdentityIsolation/Program.cs
// Integration harness for account cookies, owner-scoped SQL and cross-account isolation. Requires
// the explicit test database and web-host setup in the fixture.

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Planner.Identity;
using Planner.DataAccess.Infrastructure.Connections;
using Planner.DataAccess.Abstractions;

const string connection = "Server=(localdb)\\PlannerEditorValidation;Database=PlannerAccountsTests;Integrated Security=True;Encrypt=True;TrustServerCertificate=True";
var services = new ServiceCollection(); services.AddLogging();
services.AddDbContext<PlannerIdentityDbContext>(o => o.UseSqlServer(connection));
services.AddIdentityCore<PlannerUser>().AddEntityFrameworkStores<PlannerIdentityDbContext>();
await using var provider = services.BuildServiceProvider();
var users = provider.GetRequiredService<UserManager<PlannerUser>>();
var password = "Test!" + Guid.NewGuid().ToString("N");
var alice = await Create("alice"); var bob = await Create("bob");
var count = 0;
// Fails the harness immediately when the stated invariant is false.
void Check(bool ok, string label) { if (!ok) throw new Exception(label); count++; Console.WriteLine("PASS " + label); }
// Creates an isolated enabled Identity account for cross-account access checks.
async Task<PlannerUser> Create(string name)
{
    var user = new PlannerUser { Id = Guid.NewGuid(), UserName = "isolation-" + name + "-" + Guid.NewGuid().ToString("N") };
    var result = await users.CreateAsync(user, password);
    if (!result.Succeeded) throw new Exception(string.Join(", ", result.Errors.Select(e => e.Description)));
    await using var sql = new SqlConnection(connection); await sql.OpenAsync();
    using var cmd = sql.CreateCommand(); cmd.CommandText = "EXEC PlanningInternal.ProvisionOwner @Id,0";
    cmd.Parameters.AddWithValue("@Id", user.Id); await cmd.ExecuteNonQueryAsync();
    return user;
}
var baseUrl = args.FirstOrDefault() ?? "http://localhost:5038";
var apiUrl = args.ElementAtOrDefault(1) ?? "http://localhost:5288";
using var unauth = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
Check((await unauth.GetAsync(baseUrl + "/Routines/Search")).StatusCode == HttpStatusCode.Redirect, "MVC requires sign-in");
Check((await unauth.GetAsync(apiUrl + "/api/workouts/options")).StatusCode == HttpStatusCode.Unauthorized, "API requires sign-in");
Check((await unauth.GetAsync(baseUrl + "/css/site.css")).StatusCode == HttpStatusCode.OK, "login styling is available before signing in");
// Signs in a test account and returns an HTTP client retaining that account's cookies.
async Task<HttpClient> Login(PlannerUser user)
{
    var client = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer(), AllowAutoRedirect = false }) { BaseAddress = new Uri(baseUrl) };
    var page = await client.GetStringAsync("/Account/Login");
    var token = WebUtility.HtmlDecode(Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
    var response = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string> { ["Username"] = user.UserName!, ["Password"] = password, ["__RequestVerificationToken"] = token, ["ReturnUrl"] = "/" }));
    Check(response.StatusCode == HttpStatusCode.Redirect, "sign-in succeeds");
    page = await client.GetStringAsync("/Routines/Create");
    token = WebUtility.HtmlDecode(Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
    Check(token.Length > 0, "signed-in form has CSRF token");
    client.DefaultRequestHeaders.Add("RequestVerificationToken", token);
    return client;
}
using var a = await Login(alice); using var b = await Login(bob);
foreach (var client in new[] { a, b })
{
    var created = await client.PostAsync("/Routines/Create", new FormUrlEncodedContent(new Dictionary<string, string> { ["Name"] = "Same private name", ["TypeCode"] = "Regular" }));
    Check(created.StatusCode == HttpStatusCode.Redirect, "routine creation through authenticated API");
}
var search = await a.GetFromJsonAsync<JsonElement>("/Routines/Picker");
var id = search.GetProperty("items")[0].GetProperty("id").GetInt32();
Check(search.GetProperty("totalCount").GetInt32() == 1, "Alice sees only her routine");
var other = await b.GetFromJsonAsync<JsonElement>("/Routines/Picker");
Check(other.GetProperty("totalCount").GetInt32() == 1 && other.GetProperty("items")[0].GetProperty("id").GetInt32() != id, "Bob sees only his identically named routine");
Check((await b.GetAsync("/Routines/Details/" + id)).StatusCode == HttpStatusCode.NotFound, "another owner's URL is not accessible");
foreach (var client in new[] { a, b })
{
    var created = await client.PostAsJsonAsync("/Workouts/CreateExercise", new { name = "Shared spelling" });
    Check(created.IsSuccessStatusCode, "exercise names can repeat between accounts");
}
var aOptions = await a.GetFromJsonAsync<JsonElement>("/Workouts/Options");
var bOptions = await b.GetFromJsonAsync<JsonElement>("/Workouts/Options");
Check(aOptions.GetProperty("exercises").GetArrayLength() == 1 && bOptions.GetProperty("exercises").GetArrayLength() == 1, "exercise catalogues stay separate");
// Alternating pooled connections must never retain the previous owner.
for (var i = 0; i < 6; i++)
{
    var owner = i % 2 == 0 ? alice.Id : bob.Id;
    await using var sql = await new PlannerConnectionFactory(connection, new TestOwner(owner)).OpenConnectionAsync();
    using var command = sql.CreateCommand(); command.CommandText = "SELECT COUNT(*) FROM Planning.Routines WHERE OwnerId<>@Owner";
    command.Parameters.AddWithValue("@Owner", owner);
    Check((int)(await command.ExecuteScalarAsync())! == 0, "pooled connection isolation " + i);
}
var csrf = a.DefaultRequestHeaders.GetValues("RequestVerificationToken").Single();
a.DefaultRequestHeaders.Remove("RequestVerificationToken");
Check((await a.PostAsJsonAsync("/Workouts/CreateExercise", new { name = "No CSRF" })).StatusCode == HttpStatusCode.BadRequest, "unsafe request without CSRF token rejected");
a.DefaultRequestHeaders.Add("RequestVerificationToken", csrf);
// Submits an authenticated JSON write with an antiforgery token and returns the acknowledged
// response.
async Task<JsonObject> Post(string path, object body, HttpClient? client = null)
{
    using var response = await (client ?? a).PostAsJsonAsync(path, body);
    var text = await response.Content.ReadAsStringAsync();
    if (!response.IsSuccessStatusCode) throw new Exception(path + ": " + response.StatusCode + " " + text);
    return string.IsNullOrWhiteSpace(text) ? new JsonObject() : JsonNode.Parse(text)!.AsObject();
}
// Reads authenticated JSON using the chosen test account's client.
async Task<JsonObject> Get(string path, HttpClient? client = null) => JsonNode.Parse(await (client ?? a).GetStringAsync(path))!.AsObject();
var localToday = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, "Europe/London").DateTime);
var dateString = localToday.ToString("yyyy-MM-dd");
// A rejected activity can be corrected; repeating the corrected start after a lost response returns the same session.
var cardioToken = Guid.NewGuid();
using var rejectedStart = await a.PostAsJsonAsync("/Cardio/Start", new { creationToken = cardioToken, activity = " ", timeZoneId = "Europe/London" });
Check(rejectedStart.StatusCode == HttpStatusCode.BadRequest, "an empty cardio activity is rejected");
var correctedStart = new { creationToken = cardioToken, activity = "Swimming", timeZoneId = "Europe/London" };
var cardio = await Post("/Cardio/Start", correctedStart);
var cardioId = cardio["id"]!.GetValue<int>();
var retriedStart = await Post("/Cardio/Start", correctedStart);
Check(retriedStart["id"]!.GetValue<int>() == cardioId, "retry recovers the same cardio session");
Check((await b.GetAsync("/Cardio/Data/" + cardioId)).StatusCode == HttpStatusCode.NotFound, "cardio sessions cannot be opened by another account");
var startedTime = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(cardio["startedAtUtc"]!.GetValue<DateTimeOffset>(), "Europe/London").ToString("HH:mm");
cardio = await Post("/Cardio/Save/" + cardioId, new { expectedVersion = cardio["version"]!.GetValue<string>(), title = "Pool session", activity = "Swimming", startedTime, durationSeconds = 1200, distanceKm = 0.4m, notes = "Fixture" });
Check(cardio["distanceKm"]!.GetValue<decimal>() == 0.4m && cardio["durationSeconds"]!.GetValue<int>() == 1200, "cardio duration and decimal distance save");
var otherHistory = await Get("/Cardio/Search", b);
Check(otherHistory["totalCount"]!.GetValue<int>() == 0, "cardio history is owner scoped");
var history = await Get("/Cardio/Search");
Check(history["items"]!.AsArray().Count == 1, "cardio history includes the session");
var monthPage = await Get($"/Habits/Month?year={localToday.Year}&month={localToday.Month}&timeZoneId=Europe%2FLondon");
var tracker = monthPage["book"]!.AsObject();
var numberId = Guid.NewGuid(); var successId = Guid.NewGuid(); var workoutHabitId = Guid.NewGuid();
var definitions = new object[] {
    new { id = numberId, title = "Pages read", kind = "number", match = "all", dependencies = Array.Empty<object>() },
    new { id = successId, title = "Read enough", kind = "success", match = "all", dependencies = new object[] { new { kind = "number", habitId = numberId, comparison = "over", threshold = "10" } } },
    new { id = workoutHabitId, title = "Did cardio", kind = "success", match = "any", dependencies = new object[] { new { kind = "workout", workoutKind = "cardio" } } }
};
monthPage = await Post("/Habits/Save", new { id = tracker["id"]!.GetValue<Guid>(), month = tracker["month"]!.GetValue<string>(), title = "Daily habit tracker", timeZoneId = "Europe/London", expectedVersion = (string?)null, definitions });
tracker = monthPage["book"]!.AsObject(); var trackerId = tracker["id"]!.GetValue<Guid>();
// Finds a dated habit record in the current test tracker response.
JsonObject? Record(Guid habitId, string date) => tracker["records"]!.AsArray().OfType<JsonObject>().SingleOrDefault(r => r["habitId"]!.GetValue<Guid>() == habitId && r["date"]!.GetValue<string>() == date);
// Saves a dated habit value with the latest displayed book and record versions.
async Task PutRecord(Guid habitId, string date, string? value)
{
    var response = await Post("/Habits/Record/" + trackerId, new { habitId, date, value, expectedVersion = Record(habitId, date)?["version"]?.GetValue<string>(), bookVersion = tracker["version"]!.GetValue<string>() });
    tracker = response["book"]!.AsObject();
}
Check(Record(workoutHabitId, dateString)?["value"]?.GetValue<string>() == "Y", "recorded cardio automatically fulfils the habit");
await PutRecord(numberId, dateString, "12");
Check(Record(successId, dateString)?["value"]?.GetValue<string>() == "Y", "number threshold automatically fulfils success habit");
await PutRecord(successId, dateString, "-");
tracker = (await Get("/Habits/Data/" + trackerId))["book"]!.AsObject();
Check(Record(successId, dateString)?["value"]?.GetValue<string>() == "-", "manual override survives an unchanged source");
await PutRecord(numberId, dateString, "2");
Check(Record(successId, dateString)?["value"]?.GetValue<string>() == "N", "source becoming unfulfilled replaces manual override");
await PutRecord(numberId, dateString, "20");
Check(Record(successId, dateString)?["value"]?.GetValue<string>() == "Y", "source becoming fulfilled updates the habit again");
var timeId = Guid.NewGuid(); var allId = Guid.NewGuid(); var anyId = Guid.NewGuid();
var timedDefinitions = tracker["definitions"]!.DeepClone().AsArray();
timedDefinitions.Add(JsonSerializer.SerializeToNode(new { id = timeId, title = "Wake up", kind = "time", match = "all", dependencies = Array.Empty<object>() }));
foreach (var pair in new[] { (allId, "all"), (anyId, "any") })
    timedDefinitions.Add(JsonSerializer.SerializeToNode(new { id = pair.Item1, title = pair.Item2, kind = "success", match = pair.Item2, dependencies = new[] {
        new { kind = "number", habitId = numberId, comparison = "over", threshold = "10" },
        new { kind = "time", habitId = timeId, comparison = "before", threshold = "09:00" }
    } }));
tracker = (await Post("/Habits/Save", new { id = trackerId, month = tracker["month"]!.GetValue<string>(), title = "Daily habit tracker", timeZoneId = "Europe/London", expectedVersion = tracker["version"]!.GetValue<string>(), definitions = timedDefinitions }))["book"]!.AsObject();
Check(Record(allId, dateString)?["value"]?.GetValue<string>() == "N" && Record(anyId, dateString)?["value"]?.GetValue<string>() == "Y", "all and any distinguish one fulfilled condition from both");
await PutRecord(timeId, dateString, "08:30");
Check(Record(allId, dateString)?["value"]?.GetValue<string>() == "Y", "time before threshold fulfils the combined habit");
await PutRecord(timeId, dateString, "09:00");
Check(Record(allId, dateString)?["value"]?.GetValue<string>() == "N", "time threshold is strictly before, excluding equality");
var invalidTime = await a.PostAsJsonAsync("/Habits/Record/" + trackerId, new { habitId = timeId, date = dateString, value = "25:00", expectedVersion = Record(timeId, dateString)?["version"]?.GetValue<string>(), bookVersion = tracker["version"]!.GetValue<string>() });
Check(invalidTime.StatusCode == HttpStatusCode.BadRequest, "invalid clock time is rejected");
var excessHabits = Enumerable.Range(1, 13).Select(n => new { id = Guid.NewGuid(), title = "Habit " + n, kind = "success", match = "all", dependencies = Array.Empty<object>() }).ToArray();
var excessResponse = await a.PostAsJsonAsync("/Habits/Save", new { id = Guid.NewGuid(), month = (string?)null, title = "Over limit", timeZoneId = "Europe/London", expectedVersion = (string?)null, definitions = excessHabits });
Check(excessResponse.StatusCode == HttpStatusCode.BadRequest, "thirteenth habit is rejected on the server");
foreach (var invalid in new[] { new { date = localToday.AddDays(1).ToString("yyyy-MM-dd"), value = "1" }, new { date = localToday.AddDays(-6).ToString("yyyy-MM-dd"), value = "1" }, new { date = dateString, value = "12345" } })
{
    var response = await a.PostAsJsonAsync("/Habits/Record/" + trackerId, new { habitId = numberId, invalid.date, invalid.value, expectedVersion = Record(numberId, invalid.date)?["version"]?.GetValue<string>(), bookVersion = tracker["version"]!.GetValue<string>() });
    Check(response.StatusCode == HttpStatusCode.BadRequest, "reject future/old/overlong habit entry " + invalid.date + "/" + invalid.value);
}
Check((await b.GetAsync("/Habits/Data/" + trackerId)).StatusCode == HttpStatusCode.NotFound, "another account cannot view the tracker");
var templateId = Guid.NewGuid();
var template = await Post("/Habits/Save", new { id = templateId, month = (string?)null, title = "Reading template", timeZoneId = "Europe/London", expectedVersion = (string?)null, definitions });
var future = localToday.AddMonths(1); var futurePage = await Get($"/Habits/Month?year={future.Year}&month={future.Month}&timeZoneId=Europe%2FLondon"); var futureBook = futurePage["book"]!.AsObject();
futurePage = await Post("/Habits/Save", new { id = futureBook["id"]!.GetValue<Guid>(), month = futureBook["month"]!.GetValue<string>(), title = "Snapshot", timeZoneId = "Europe/London", expectedVersion = (string?)null, definitions = Array.Empty<object>(), importTemplateId = templateId });
futureBook = futurePage["book"]!.AsObject(); var imported = futureBook["definitions"]!.AsArray();
Check(imported[0]!["id"]!.GetValue<Guid>() != numberId && imported[1]!["dependencies"]![0]!["habitId"]!.GetValue<Guid>() == imported[0]!["id"]!.GetValue<Guid>(), "template import remaps internal habit dependencies");
await Post("/Habits/Delete/" + templateId, new { expectedVersion = template["book"]!["version"]!.GetValue<string>() });
futureBook = (await Get("/Habits/Data/" + futureBook["id"]!.GetValue<Guid>()))["book"]!.AsObject();
Check(futureBook["definitions"]!.AsArray().Count == 3, "deleting template leaves imported monthly snapshot intact");
await Post("/Cardio/Delete/" + cardioId, new { expectedVersion = cardio["version"]!.GetValue<string>() });
tracker = (await Get("/Habits/Data/" + trackerId))["book"]!.AsObject();
Check(Record(workoutHabitId, dateString)?["value"]?.GetValue<string>() == "N", "deleting cardio updates the linked habit");
var context = await Get("/Entries/Context"); var calendarVersion = context["calendarVersion"]!.GetValue<string>();
var taskResult = await Post("/Entries/Save", new { creationToken = Guid.NewGuid(), calendarVersion, definition = new { type = "T", title = "Daily task", isRecurring = true, isScheduled = true, weekdayMask = 127, sameTimeEveryDay = true } });
var taskId = taskResult["id"]!.GetValue<int>();
var appointmentResult = await Post("/Entries/Save", new { creationToken = Guid.NewGuid(), calendarVersion, definition = new { type = "A", title = "Daily event", isRecurring = true, isScheduled = true, weekdayMask = 127, sameTimeEveryDay = true, isAllDay = true } });
var appointmentId = appointmentResult["id"]!.GetValue<int>();
var tomorrowBit = 1 << (((int)localToday.DayOfWeek + 7) % 7);
var notTodayResult = await Post("/Entries/Save", new { creationToken = Guid.NewGuid(), calendarVersion, definition = new { type = "T", title = "Different weekday task", isRecurring = true, isScheduled = true, weekdayMask = tomorrowBit, sameTimeEveryDay = true } });
var entryHabit = Guid.NewGuid(); var attendedHabit = Guid.NewGuid(); var neutralHabit = Guid.NewGuid();
var expanded = tracker["definitions"]!.DeepClone().AsArray();
foreach (var pair in new[] { (entryHabit, taskId), (attendedHabit, appointmentId), (neutralHabit, notTodayResult["id"]!.GetValue<int>()) })
    expanded.Add(JsonSerializer.SerializeToNode(new { id = pair.Item1, title = "Occurrence " + pair.Item2, kind = "success", match = "all", dependencies = new[] { new { kind = "entry", entryId = pair.Item2 } } }));
tracker = (await Post("/Habits/Save", new { id = trackerId, month = tracker["month"]!.GetValue<string>(), title = "Daily habit tracker", timeZoneId = "Europe/London", expectedVersion = tracker["version"]!.GetValue<string>(), definitions = expanded }))["book"]!.AsObject();
Check(Record(neutralHabit, dateString)?["value"]?.GetValue<string>() == "-", "no scheduled dependent item means neutral dash");
var taskView = await Get("/Entries/Data/" + taskId);
await Post("/Entries/Action/" + taskId, new { action = "Complete", date = dateString, expectedVersion = taskView["entry"]!["version"]!.GetValue<string>(), calendarVersion });
tracker = (await Get("/Habits/Data/" + trackerId))["book"]!.AsObject();
Check(Record(entryHabit, dateString)?["value"]?.GetValue<string>() == "Y", "explicit recurring-task completion fulfils habit");
var appointmentView = await Get("/Entries/Data/" + appointmentId);
await Post("/Entries/Action/" + appointmentId, new { action = "Attend", date = dateString, selected = true, expectedVersion = appointmentView["entry"]!["version"]!.GetValue<string>(), calendarVersion });
tracker = (await Get("/Habits/Data/" + trackerId))["book"]!.AsObject();
Check(Record(attendedHabit, dateString)?["value"]?.GetValue<string>() == "Y", "attendance fulfils event habit");
appointmentView = await Get("/Entries/Data/" + appointmentId);
await Post("/Entries/Action/" + appointmentId, new { action = "Attend", date = dateString, selected = false, expectedVersion = appointmentView["entry"]!["version"]!.GetValue<string>(), calendarVersion });
tracker = (await Get("/Habits/Data/" + trackerId))["book"]!.AsObject();
Check(Record(attendedHabit, dateString)?["value"]?.GetValue<string>() == "N", "undoing attendance updates event habit");
var oldDate = localToday.AddDays(-6);
if (oldDate.Month == localToday.Month)
{
    await using var sql = await new PlannerConnectionFactory(connection, new TestOwner(alice.Id)).OpenConnectionAsync();
    using var command = sql.CreateCommand();
    command.CommandText = "INSERT Planning.HabitRecords(BookId,HabitId,[Date],[Value],AutoState) VALUES(@Book,@Habit,@Date,N'Y',N'old-state')";
    command.Parameters.AddWithValue("@Book", trackerId); command.Parameters.AddWithValue("@Habit", attendedHabit); command.Parameters.AddWithValue("@Date", oldDate.ToDateTime(TimeOnly.MinValue));
    await command.ExecuteNonQueryAsync();
    tracker = (await Get("/Habits/Data/" + trackerId))["book"]!.AsObject();
    Check(Record(attendedHabit, oldDate.ToString("yyyy-MM-dd"))?["value"]?.GetValue<string>() == "Y", "automatic refresh leaves records older than five days frozen");
}
var lockedCardio = await Post("/Cardio/Start", new { creationToken = Guid.NewGuid(), activity = "Running", timeZoneId = "Europe/London" });
var lockedId = lockedCardio["id"]!.GetValue<int>();
await using (var sql = await new PlannerConnectionFactory(connection, new TestOwner(alice.Id)).OpenConnectionAsync())
{
    using var command = sql.CreateCommand(); command.CommandText = "UPDATE Planning.CardioSessions SET CreatedOnUtc=DATEADD(HOUR,-25,SYSUTCDATETIME()) WHERE Id=@Id"; command.Parameters.AddWithValue("@Id", lockedId); await command.ExecuteNonQueryAsync();
}
lockedCardio = await Get("/Cardio/Data/" + lockedId);
var lockedSave = await a.PostAsJsonAsync("/Cardio/Save/" + lockedId, new { expectedVersion = lockedCardio["version"]!.GetValue<string>(), title = "Late change", activity = "Running", startedTime, durationSeconds = 30 });
Check(lockedSave.StatusCode == HttpStatusCode.BadRequest, "cardio locks after 24 hours");
await Post("/Cardio/Delete/" + lockedId, new { expectedVersion = lockedCardio["version"]!.GetValue<string>() });
Check((await a.GetAsync("/Cardio/Data/" + lockedId)).StatusCode == HttpStatusCode.NotFound, "locked cardio session can still be deleted");
// Keep a disposable browser fixture account; never credentials for a real account.
var fixture = Path.Combine(AppContext.BaseDirectory, "browser-fixture.json");
await File.WriteAllTextAsync(fixture, JsonSerializer.Serialize(new { username = bob.UserName, password }));
alice.SecurityStamp = Guid.NewGuid().ToString(); alice.IsEnabled = false; await users.UpdateAsync(alice);
Check((await a.GetAsync("/Routines/Search")).StatusCode == HttpStatusCode.Redirect, "disabled account loses existing session");
Console.WriteLine($"{count} identity/isolation checks passed. Disposable fixture accounts remain only in PlannerAccountsTests.");

/// <summary>
/// Fixed account context used by the integration harness to exercise SQL ownership isolation.
/// </summary>
sealed record TestOwner(Guid Id) : IPlannerOwner;

