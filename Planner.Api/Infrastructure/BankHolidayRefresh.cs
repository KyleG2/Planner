// Planner.Api/Infrastructure/BankHolidayRefresh.cs
// Serializes and throttles GOV.UK calendar downloads while preserving the last valid database cache
// on failure.

using System.Globalization;
using System.Text.Json;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Schedule;

namespace Planner.Api.Infrastructure;

// One refresh at a time across requests. Keep the last good database cache on any
// download/validation failure, and avoid retrying a failing upstream on every view.
/// <summary>
/// Serializes and throttles GOV.UK calendar downloads while preserving the last valid database cache
/// on failure.
/// </summary>
public sealed class BankHolidayRefresh(IHttpClientFactory clients, IServiceScopeFactory scopes,
    TimeProvider clock, IConfiguration configuration, ILogger<BankHolidayRefresh> logger)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private DateTimeOffset nextAttempt;

    /// <summary>
    /// Refreshes the shared cache when due or forced, validates every regional feed row and returns a
    /// warning instead of discarding good cached data.
    /// </summary>
    public async Task<string?> RefreshAsync(bool force, CancellationToken cancellationToken)
    {
        if (!configuration.GetValue("Schedule:BankHolidaySyncEnabled", true))
            return force ? "Automatic bank-holiday downloads are disabled in this environment." : null;
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (!force && clock.GetUtcNow() < nextAttempt) return null;
            using var scope = scopes.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<IScheduleRepository>();
            var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            var snapshot = await repository.GetAsync(today, today, cancellationToken);
            if (!force && snapshot.Settings.BankHolidaysLastUpdatedUtc is DateTime updated && clock.GetUtcNow().UtcDateTime - updated < TimeSpan.FromHours(24))
            {
                nextAttempt = new DateTimeOffset(updated, TimeSpan.Zero).AddHours(24);
                return null;
            }
            nextAttempt = clock.GetUtcNow().AddMinutes(10);
            try
            {
                using var response = await clients.CreateClient("BankHolidays").GetAsync("https://www.gov.uk/bank-holidays.json", cancellationToken);
                response.EnsureSuccessStatusCode();
                using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
                var holidays = new List<BankHolidayImportData>();
                foreach (var region in new[] { "england-and-wales", "scotland", "northern-ireland" })
                {
                    var events = json.RootElement.GetProperty(region).GetProperty("events");
                    if (events.GetArrayLength() == 0) throw new FormatException("An empty holiday region was returned.");
                    foreach (var item in events.EnumerateArray())
                    {
                        var name = item.GetProperty("title").GetString();
                        if (string.IsNullOrWhiteSpace(name) || name.Length > 150 ||
                            !DateOnly.TryParseExact(item.GetProperty("date").GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                            throw new FormatException("The holiday feed contains invalid values.");
                        holidays.Add(new BankHolidayImportData(region, date, name));
                    }
                }
                if (holidays.GroupBy(h => (h.Region, h.Date)).Any(g => g.Count() > 1)) throw new FormatException("The holiday feed contains duplicate dates.");
                await repository.ReplaceBankHolidaysAsync(holidays, cancellationToken);
                nextAttempt = clock.GetUtcNow().AddHours(24);
                return null;
            }
            catch (Exception exception) when (exception is HttpRequestException or JsonException or FormatException or KeyNotFoundException or InvalidOperationException || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Bank holidays could not be refreshed; keeping the last good cache");
                return "GOV.UK could not be reached or returned an invalid calendar. Previously downloaded bank holidays and your manual holidays have been kept. Try refreshing again later.";
            }
        }
        finally { gate.Release(); }
    }
}
