// Planner.Business/Services/HabitService.cs
// Habit rules between API endpoints/background refresh and HabitRepository. Monthly records have a
// bounded correction window; independent templates supply copied definitions.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Planner.DataAccess.Contracts.Habits;
using Planner.DataAccess.Exceptions;
using Planner.DataAccess.Repositories;

namespace Planner.Business.Services;

/// <summary>
/// Manages monthly trackers and templates, correction windows and automatic success conditions within
/// a shared transaction.
/// </summary>
public sealed class HabitService(HabitRepository repository, TimeProvider clock)
{
    /// <summary>
    /// Refreshes editable automatic results and loads the month's tracker or returns an unsaved empty
    /// tracker for that month.
    /// </summary>
    public Task<HabitPage> MonthAsync(int year, int month, string zoneId, CancellationToken token)
    {
        if (year is < 1900 or > 9998 || month is < 1 or > 12) throw new ArgumentException("Choose a valid month and year.");
        var zone = CardioService.Zone(zoneId); var date = new DateOnly(year, month, 1);
        return repository.TransactionAsync(async store =>
        {
            var state = await FreshAsync(store);
            date = ClampMonth(date, state.Books, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime));
            var book = state.Books.SingleOrDefault(b => b.Month == date) ?? new HabitBook { Id = Guid.NewGuid(), Month = date, Title = "Daily habit tracker", TimeZoneId = zone.Id };
            return Page(book, state);
        }, token);
    }
    /// <summary>
    /// Refreshes automatic results and returns an existing tracker or template with its correction
    /// boundaries.
    /// </summary>
    public Task<HabitPage> GetAsync(Guid id, CancellationToken token) => repository.TransactionAsync(async store =>
    {
        var state = await FreshAsync(store);
        return Page(Find(state, id), state);
    }, token);
    /// <summary>
    /// Filters independent templates by title and returns ten per page, newest modified first.
    /// </summary>
    public Task<object> TemplatesAsync(string? name, int page, CancellationToken token)
    {
        if (name?.Length > 100 || page < 1) throw new ArgumentException("Choose a valid template search.");
        return repository.TransactionAsync<object>(async store =>
        {
            var state = await store.LoadAsync();
            var books = state.Books.Where(b => b.Month is null && (string.IsNullOrWhiteSpace(name) || b.Title.Contains(name.Trim(), StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(b => b.ModifiedOnUtc).ToArray();
            var pages = Math.Max(1, (books.Length + 9) / 10); page = Math.Min(page, pages);
            return new { items = books.Skip((page - 1) * 10).Take(10).Select(b => new { b.Id, b.Title, b.ModifiedOnUtc, habitCount = b.Definitions.Count }), totalCount = books.Length, pageNumber = page, totalPages = pages };
        }, token);
    }
    /// <summary>Lists earlier habit-bearing months without refreshing or writing records.</summary>
    public Task<object> SetupSourcesAsync(int year, int month, CancellationToken token)
    {
        if (year is < 1900 or > 9998 || month is < 1 or > 12) throw new ArgumentException("Choose a valid target month.");
        return repository.TransactionAsync<object>(async store =>
        {
            var books = (await store.LoadAsync()).Books;
            var target = new DateOnly(year, month, 1);
            object Preview(HabitBook b) => new { b.Id, b.Month, b.Title, b.Version,
                habits = HabitTimeline.Setup(b).Select(h => new { h.Title, h.Kind, automatic = h.Dependencies.Count > 0 }),
                earlier = HabitTimeline.Earlier(b).Select(h => new { h.Id, h.Title, h.Kind, automatic = h.Dependencies.Count > 0 }) };
            return new { months = EligibleSetupMonths(books,target).Select(Preview) };
        }, token);
    }
    /// <summary>Earlier populated months are copy sources; empty, target, future and template books are excluded.</summary>
    public static IEnumerable<HabitBook> EligibleSetupMonths(IEnumerable<HabitBook> books, DateOnly target) =>
        books.Where(b => b.Month < target && (HabitTimeline.Setup(b).Count > 0 || HabitTimeline.Earlier(b).Count > 0)).OrderByDescending(b => b.Month);
    /// <summary>Copies only definitions into an empty target, preserving records and every retained source book.</summary>
    public static List<HabitDefinition> CopySetup(SaveHabitBook input, IEnumerable<HabitBook> books)
    {
        var all = books.ToArray();
        if(input.Month is not null && all.Any(b => b.Month == input.Month && b.Id != input.Id))
            throw Stale();
        if (input.Definitions.Count > 0 || all.Any(b => (b.Id == input.Id || input.Month is not null && b.Month == input.Month) && b.Definitions.Count > 0))
            throw new ArgumentException("This month already has habits. Reload instead of replacing its setup.");
        if (input.ImportMonthId is not null && input.ImportTemplateId is not null) throw new ArgumentException("Choose one setup source.");
        var source = all.SingleOrDefault(b => b.Id == (input.ImportMonthId ?? input.ImportTemplateId)) ?? throw new ArgumentException("This setup source is unavailable.");
        if (source.Id == input.Id || input.ImportMonthId is not null && (input.Month is null || source.Month is null || source.Month >= input.Month) ||
            input.ImportTemplateId is not null && source.Month is not null)
            throw new ArgumentException("Choose an earlier month with habits, or a retained template.");
        if (input.ImportMonthId is not null && string.IsNullOrEmpty(input.ImportSourceVersion) ||
            (input.ImportMonthId is not null || input.ImportSourceVersion is not null) && input.ImportSourceVersion != source.Version)
            throw Stale();
        var setup=HabitTimeline.Setup(source);
        var extras=input.ImportEarlierHabitIds ?? [];
        var earlier=HabitTimeline.Earlier(source).Where(h=>extras.Contains(h.Id)).ToList();
        if (earlier.Count != extras.Count) throw Stale();
        setup.AddRange(earlier);
        if (setup.Count==0 && source.Month.HasValue) throw new ArgumentException("Choose at least one habit to reuse.");
        if (setup.Count>12) throw new ArgumentException("Choose up to twelve habits.");
        if (setup.Any(h=>h.Dependencies.Any(d=>d.HabitId is Guid id && setup.All(s=>s.Id!=id))))
            throw new ArgumentException("Also select the earlier habits used by the automatic conditions.");
        return Snapshot(setup);
    }
    /// <summary>
    /// Returns the account's recurring-entry and exercise choices for habit conditions.
    /// </summary>
    public Task<object> OptionsAsync(CancellationToken token) => repository.TransactionAsync<object>(async store =>
    {
        var state = await store.LoadAsync();
        return new { entries = state.Planner.Entries.Where(e => e.IsRecurring && e.Type is "R" or "T" or "A").Select(e => new { e.Id, e.Title, e.Type, e.IsScheduled }), state.Exercises };
    }, token);
    /// <summary>
    /// Validates layout changes, template imports and frozen-record constraints before saving
    /// definitions and refreshing results.
    /// </summary>
    public Task<HabitPage> SaveAsync(SaveHabitBook input, CancellationToken token) => repository.TransactionAsync(async store =>
    {
        var state = await FreshAsync(store); var previous = state.Books.SingleOrDefault(b => b.Id == input.Id);
        if (input.Id == Guid.Empty || input.Definitions is null || input.Title?.Trim().Length is not (>= 1 and <= 100)) throw new ArgumentException("Enter a title of 1 to 100 characters.");
        CardioService.Zone(input.TimeZoneId);
        if (input.ExpectedVersion is not null) PlannerEntryService.Version(input.ExpectedVersion);
        if (previous?.Version != input.ExpectedVersion) throw Stale();
        if (previous is not null && (previous.Month != input.Month || previous.TimeZoneId != input.TimeZoneId)) throw new ArgumentException("A tracker keeps the month and time zone it was created with.");
        if (input.Month is DateOnly month && (month.Day != 1 || month.Year is < 1900 or > 9998)) throw new ArgumentException("Choose a valid month.");
        if (!Page(previous ?? new HabitBook { Month = input.Month, TimeZoneId = input.TimeZoneId }).CanEditLayout)
            throw new ArgumentException("This month's tracker is frozen. Choose a recent or future month to edit its habits.");
        // An import creates independent habit IDs and rewrites internal dependencies; it never links
        // a monthly tracker back to the template.
        if (input.ImportTemplateId is not null || input.ImportMonthId is not null)
            input = input with { Definitions = CopySetup(input, state.Books) };
        if (input.Month is DateOnly targetMonth)
        {
            var today = Page(previous ?? new HabitBook { Month=targetMonth, TimeZoneId=input.TimeZoneId }).Today;
            var effective = input.EffectiveDate ?? (today > targetMonth ? today : targetMonth);
            var definitions = input.DeleteUnusedHabitId is Guid unused && previous is not null
                ? HabitTimeline.DeleteUnused(previous,unused)
                : input.CancelHabitId is Guid cancelId && input.CancelVersionFrom is DateOnly cancelFrom && previous is not null
                ? HabitTimeline.CancelVersion(previous,cancelId,cancelFrom,today)
                : HabitTimeline.Apply(previous,input.Definitions,targetMonth,effective,today);
            if (input.DeleteUnusedHabitId.HasValue && (previous is null || input.CancelHabitId.HasValue))
                throw new ArgumentException("Choose one existing unused habit.");
            if ((input.CancelHabitId is null) != (input.CancelVersionFrom is null)) throw new ArgumentException("Choose the habit and future revision together.");
            for (var date=today > targetMonth ? today : targetMonth; date<targetMonth.AddMonths(1); date=date.AddDays(1))
                ValidateDefinitions(definitions.Select(h=>HabitTimeline.At(h,date)).Where(h=>h is not null).Cast<HabitDefinition>().ToList(),state);
            input=input with { Definitions=definitions, Title=input.Title.Trim() };
            await store.SaveBookAsync(input);
            var refreshed=await FreshAsync(store);
            return Page(Find(refreshed,input.Id),refreshed);
        }
        ValidateDefinitions(input.Definitions, state);
        // Layout edits may clear editable values, but must preserve the meaning of records already
        // outside the correction window.
        if (previous is not null)
        {
            foreach (var old in previous.Definitions)
            {
                var next = input.Definitions.SingleOrDefault(d => d.Id == old.Id);
                if (next is not null && old.Dependencies.Count > 0 && next.Dependencies.Count == 0)
                    foreach (var record in previous.Records.Where(r => r.HabitId == old.Id && r.Date >= Page(previous).EditableFrom))
                    { record.AutoState = null; await store.SetAsync(previous.Id, record); }
                if (next is null || old.Kind != next.Kind)
                {
                    if (previous.Records.Any(r => r.HabitId == old.Id && r.Date < Page(previous).EditableFrom))
                        throw new ArgumentException("A habit with frozen records cannot be removed or changed to another kind. Use a new month or template for that change.");
                    if (next is not null)
                        foreach (var record in previous.Records.Where(r => r.HabitId == old.Id))
                        { record.Value = null; record.AutoState = null; await store.SetAsync(previous.Id, record); }
                }
            }
        }
        input = input with { Title = input.Title.Trim() }; await store.SaveBookAsync(input);
        var saved = await FreshAsync(store);
        return Page(Find(saved, input.Id), saved);
    }, token);
    /// <summary>
    /// Checks book and record versions and the correction window, then applies an explicit value
    /// between automatic refreshes.
    /// </summary>
    public Task<HabitPage> RecordAsync(Guid id, SaveHabitRecord input, CancellationToken token) => repository.TransactionAsync(async store =>
    {
        // Validate the client's record version before automatic refresh: a source
        // change may legitimately update its value, then this explicit choice wins.
        var state = await store.LoadAsync(); var book = Find(state, id); var page = Page(book);
        if (book.Version != input.BookVersion) throw Stale();
        if (book.Month is null || input.Date < page.EditableFrom || input.Date > page.Today ||
            input.Date.Year != book.Month.Value.Year || input.Date.Month != book.Month.Value.Month)
            throw new ArgumentException("You can change today and the previous five days only.");
        var identity = book.Definitions.SingleOrDefault(h => h.Id == input.HabitId) ?? throw Missing();
        var habit = HabitTimeline.ForRecord(identity,input.Date,page.Today) ?? throw new ArgumentException("This habit was not tracked on that date.");
        var value = ValidateValue(habit.Kind, input.Value);
        var old = book.Records.SingleOrDefault(r => r.HabitId == input.HabitId && r.Date == input.Date);
        if (old?.Version != input.ExpectedVersion) throw Stale();
        if (identity.EffectiveFrom > input.Date)
        {
            if (value is null) return Page(book,state);
            HabitTimeline.ExtendTo(identity,input.Date);
            await store.SaveBookAsync(new(book.Id,book.Month,book.Title,book.TimeZoneId,book.Version,book.Definitions,null));
        }
        await SyncAsync(store, state);
        var record = book.Records.SingleOrDefault(r => r.HabitId == input.HabitId && r.Date == input.Date)
            ?? new HabitRecord { HabitId = input.HabitId, Date = input.Date };
        if (!book.Records.Contains(record)) book.Records.Add(record);
        record.Value = value; await store.SetAsync(book.Id, record);
        // A number/time edit may change a dependent success habit on this date.
        await SyncAsync(store, state);
        var saved = await store.LoadAsync();
        return Page(Find(saved, id), saved);
    }, token);
    /// <summary>
    /// Deletes only an independent template whose displayed version still matches.
    /// </summary>
    public Task<bool> DeleteTemplateAsync(Guid id, string version, CancellationToken token) => repository.TransactionAsync(async store =>
    {
        var book = Find(await store.LoadAsync(), id);
        if (book.Month is not null) throw new ArgumentException("Only templates can be deleted here.");
        if (book.Version != version) throw Stale();
        await store.SaveBookAsync(new(book.Id, null, book.Title, book.TimeZoneId, version, book.Definitions, null), true); return true;
    }, token);
    /// <summary>
    /// Re-evaluates editable automatic success records in one owner-scoped transaction and reports
    /// whether anything changed.
    /// </summary>
    public Task<bool> RefreshAsync(CancellationToken token) => repository.TransactionAsync(async store => await SyncAsync(store, await store.LoadAsync()), token);
    /// <summary>
    /// Loads habit source state, applies automatic updates and reloads only when those updates
    /// changed persisted records.
    /// </summary>
    private async Task<HabitState> FreshAsync(HabitRepository.Store store)
    {
        var state = await store.LoadAsync(); return await SyncAsync(store, state) ? await store.LoadAsync() : state;
    }
    /// <summary>
    /// Computes today and the five-day correction boundary in the tracker's retained time zone.
    /// </summary>
    private HabitPage Page(HabitBook book, HabitState? state = null)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), CardioService.Zone(book.TimeZoneId)).DateTime);
        var from = today.AddDays(-5);
        var canEditLayout = book.Month is null || book.Month.Value.AddMonths(1) > today;
        Guid[] deletable = state is not null && canEditLayout && book.Month is not null
            ? book.Definitions.Where(habit => HabitTimeline.DeletionBlock(book, habit) is null).Select(habit => habit.Id).ToArray()
            : [];
        return new(book, today, from, canEditLayout, state is null ? null : FirstLoggedDate(state.Books), deletable,
            state is null ? null : NavigationFrom(state.Books,today));
    }
    /// <summary>
    /// Finds the earliest persisted monthly result. Empty layouts and independent templates do not
    /// extend history; a cleared record still preserves the date on which tracking began.
    /// </summary>
    public static DateOnly? FirstLoggedDate(IEnumerable<HabitBook> books) =>
        books.Where(b => b.Month is not null).SelectMany(b => b.Records).Select(r => (DateOnly?)r.Date).Min();

    /// <summary>
    /// Allow corrections before the first recorded result, including across a month boundary
    /// when the previous month already has a layout.
    /// </summary>
    public static DateOnly NavigationFrom(IEnumerable<HabitBook> books, DateOnly today)
    {
        var earliest = today.AddDays(-5);
        var month = new DateOnly(today.Year,today.Month,1);
        if (earliest < month && !books.Any(b=>b.Month==month.AddMonths(-1) && b.Definitions.Count>0))
            earliest=month;
        var first=FirstLoggedDate(books);
        return first < earliest ? first.Value : earliest;
    }

    /// <summary>
    /// Keep the first available tracker month reachable.
    /// </summary>
    public static DateOnly ClampMonth(DateOnly requested, IEnumerable<HabitBook> books, DateOnly today)
    {
        var first = NavigationFrom(books,today);
        var minimum = new DateOnly(first.Year, first.Month, 1);
        return requested < minimum ? minimum : requested;
    }

    /// <summary>
    /// Recalculates applicable success conditions while preserving manual values until the automatic
    /// rule fingerprint changes.
    /// </summary>
    private async Task<bool> SyncAsync(HabitRepository.Store store, HabitState state)
    {
        var changed = false; var rules = new EntryRules(state.Planner, clock.GetUtcNow());
        foreach (var book in state.Books.Where(b => b.Month is not null))
        {
            var page = Page(book); var month = book.Month!.Value;
            if (month > page.Today || month.AddMonths(1) <= page.EditableFrom) continue;
            foreach (var identity in book.Definitions)
            {
                for (var date = page.EditableFrom > month ? page.EditableFrom : month; date <= page.Today && date.Month == month.Month; date = date.AddDays(1))
                {
                    var habit=HabitTimeline.At(identity,date);
                    if(habit is null || habit.Kind!="success" || habit.Dependencies.Count==0)continue;
                    var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new {habit.Match,habit.Dependencies}))));
                    var checks=habit.Dependencies.Select(d=>Evaluate(d,date,book,state,rules)).Where(v=>v.HasValue).Select(v=>v!.Value).ToArray();
                    var value=checks.Length==0 ? "-" : (habit.Match=="any" ? checks.Any(v=>v) : checks.All(v=>v)) ? "Y" : "N";
                    var fingerprint=hash+value;
                    var record=book.Records.SingleOrDefault(r=>r.HabitId==habit.Id && r.Date==date);
                    if(record?.AutoState==fingerprint)continue;
                    record??=new HabitRecord {HabitId=habit.Id,Date=date};
                    if(!book.Records.Contains(record))book.Records.Add(record);
                    record.Value=value;record.AutoState=fingerprint;
                    await store.SetAsync(book.Id,record);changed=true;
                }
            }
        }
        return changed;
    }
    /// <summary>
    /// Evaluates one dependency; null means a dated entry does not apply and is excluded from all-or-
    /// any matching.
    /// </summary>
    public static bool? Evaluate(HabitDependency dependency, DateOnly date, HabitBook book, HabitState state, EntryRules rules)
    {
        if (dependency.Kind == "entry")
        {
            var entry = state.Planner.Entries.SingleOrDefault(e => e.Id == dependency.EntryId);
            if (entry is null || !rules.Occurs(entry, date)) return null;
            return entry.Outcomes.Any(o => o.Date == date && o.IsFulfilled);
        }
        if (dependency.Kind == "workout") return state.Workouts.Any(w => w.Date == date && (dependency.WorkoutKind == "any" || w.Kind == dependency.WorkoutKind));
        if (dependency.Kind == "exercise") return state.Workouts.Any(w => w.Date == date && w.ExerciseId == dependency.ExerciseId);
        var source=book.Definitions.SingleOrDefault(h=>h.Id==dependency.HabitId);
        if(source is null || HabitTimeline.At(source,date) is null)return null;
        var value = book.Records.SingleOrDefault(r => r.HabitId == dependency.HabitId && r.Date == date)?.Value;
        if (value is null) return false;
        if (dependency.Kind == "number")
        {
            var actual = decimal.Parse(value, CultureInfo.InvariantCulture); var threshold = decimal.Parse(dependency.Threshold!, CultureInfo.InvariantCulture);
            return dependency.Comparison == "over" ? actual > threshold : actual < threshold;
        }
        var time = TimeOnly.ParseExact(value, "HH:mm", CultureInfo.InvariantCulture); var target = TimeOnly.ParseExact(dependency.Threshold!, "HH:mm", CultureInfo.InvariantCulture);
        return dependency.Comparison == "before" ? time < target : time > target;
    }
    /// <summary>
    /// Normalizes success, clock-time or four-digit numeric values and rejects values incompatible
    /// with the habit kind.
    /// </summary>
    public static string? ValidateValue(string kind, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        value = value.Trim();
        if (kind == "success" && value is "Y" or "N" or "-") return value;
        if (kind == "time" && TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) return time.ToString("HH:mm");
        if (kind == "number" && Regex.IsMatch(value, @"^-?\d+(\.\d+)?$") && value.Count(char.IsDigit) <= 4 && decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
            return number.ToString("0.###", CultureInfo.InvariantCulture);
        throw new ArgumentException(kind == "number" ? "Use at most four digits in total, excluding the minus sign and decimal point." : "Choose a tick, cross or dash, or enter a valid time.");
    }
    /// <summary>
    /// Checks habit limits, unique identities and dependencies against the account's planner,
    /// catalogue and same-book habits.
    /// </summary>
    private static void ValidateDefinitions(List<HabitDefinition> definitions, HabitState state)
    {
        if (definitions.Count > 12 || definitions.Any(d => d is null || d.Id == Guid.Empty) || definitions.Select(d => d.Id).Distinct().Count() != definitions.Count)
            throw new ArgumentException("A tracker can have up to 12 distinct habits.");
        foreach (var habit in definitions)
        {
            habit.Title = habit.Title?.Trim() ?? "";
            if (habit.Title.Length is < 1 or > 100 || habit.Kind is not ("success" or "time" or "number") || habit.Match is not ("all" or "any") ||
                habit.Dependencies is null || habit.Dependencies.Count > 20 || habit.Kind != "success" && habit.Dependencies.Count > 0)
                throw new ArgumentException("Choose a habit kind, a title up to 100 characters, and up to 20 conditions for success habits.");
            foreach (var d in habit.Dependencies)
            {
                if (d is null) throw new ArgumentException("Choose a valid condition.");
                if (d.Kind == "entry")
                {
                    if (!state.Planner.Entries.Any(e => e.Id == d.EntryId && e.IsRecurring && e.Type is "R" or "T" or "A")) throw new ArgumentException("Choose a recurring item from your own planner.");
                }
                else if (d.Kind == "exercise")
                { if (!state.Exercises.Any(e => e.Id == d.ExerciseId)) throw new ArgumentException("Choose an exercise from your catalogue."); }
                else if (d.Kind == "workout")
                { if (d.WorkoutKind is not ("any" or "strength" or "cardio")) throw new ArgumentException("Choose the workout type."); }
                else if (d.Kind is "number" or "time")
                {
                    if (!definitions.Any(h => h.Id == d.HabitId && h.Kind == d.Kind) || d.Comparison is null ||
                        (d.Kind == "number" ? d.Comparison is not ("over" or "under") : d.Comparison is not ("before" or "after")) || ValidateValue(d.Kind, d.Threshold) is null)
                        throw new ArgumentException($"Check '{habit.Title}': its {d.Kind} condition needs an active source, a comparison and a threshold. Update dependent conditions before retiring or changing their source habit.");
                }
                else throw new ArgumentException("Choose a supported habit condition.");
            }
        }
    }
    /// <summary>
    /// Deep-copies template definitions with new habit IDs and rewrites internal habit dependencies
    /// to the copied identities.
    /// </summary>
    public static List<HabitDefinition> Snapshot(List<HabitDefinition> definitions)
    {
        var copy = JsonSerializer.Deserialize<List<HabitDefinition>>(JsonSerializer.Serialize(definitions))!;
        // Remap only dependencies within the copied habit graph; planner-entry and exercise
        // identities still refer to the account's existing sources.
        var ids = copy.ToDictionary(h => h.Id, _ => Guid.NewGuid());
        foreach (var habit in copy) { habit.EffectiveFrom=null; habit.RetiredFrom=null; habit.Versions=[];habit.ReplacesHabitId=null;habit.ReplacementPreviousRetiredFrom=null; habit.Id = ids[habit.Id]; habit.Dependencies = habit.Dependencies.Select(d => d.HabitId is Guid source ? d with { HabitId = ids[source] } : d).ToList(); }
        return copy;
    }
    /// <summary>
    /// Finds a tracker or template in the current owner snapshot or raises the translated missing-
    /// data failure.
    /// </summary>
    private static HabitBook Find(HabitState state, Guid id) => state.Books.SingleOrDefault(b => b.Id == id) ?? throw Missing();
    /// <summary>
    /// Creates the missing-tracker error category consumed by the API exception handler.
    /// </summary>
    private static PlannerDataException Missing() => new(PlannerDataError.NotFound, 51703, "The tracker no longer exists.");
    /// <summary>
    /// Creates the stale-tracker error category that forces the client to reload before another edit.
    /// </summary>
    private static PlannerDataException Stale() => new(PlannerDataError.StaleState, 51701, "The tracker changed. Reload before editing.");
}
