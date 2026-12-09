// Planner App/Clients/Schedule/ScheduleApiClient.cs
// MVC-to-API HTTP boundary. Reads calendar snapshots, submits versioned edits and requests bank-
// holiday refreshes through the API.

using Planner_App.Models.Schedule;

namespace Planner_App.Clients.Schedule;

/// <summary>
/// Reads calendar snapshots, submits versioned edits and requests bank-holiday refreshes through the
/// API.
/// </summary>
public sealed class ScheduleApiClient(HttpClient client)
{
    /// <summary>
    /// Fetches a month snapshot, allowing the API to choose the current year or month when omitted.
    /// </summary>
    public async Task<ScheduleViewModel> GetAsync(int? year, int? month, CancellationToken cancellationToken, bool includeEstimates = false)
    {
        var query = $"api/schedule?year={year}&month={month}&includeEstimates={includeEstimates.ToString().ToLowerInvariant()}";
        using var response = await client.GetAsync(query, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await response.Content.ReadFromJsonAsync<ScheduleViewModel>(cancellationToken)
            ?? throw new HttpRequestException("The schedule service returned no data.");
    }
    /// <summary>
    /// Posts one versioned schedule command and requires the API to acknowledge success.
    /// </summary>
    public async Task EditAsync(ScheduleEditRequest edit, CancellationToken cancellationToken)
    {
        using var response = await client.PostAsJsonAsync("api/schedule/edits", edit, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }
    /// <summary>
    /// Requests a forced bank-holiday refresh and returns its optional user-facing warning.
    /// </summary>
    public async Task<string?> RefreshAsync(CancellationToken cancellationToken)
    {
        using var response = await client.PostAsJsonAsync("api/schedule/bank-holidays/refresh", new { }, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return (await response.Content.ReadFromJsonAsync<RefreshResult>(cancellationToken))?.Warning;
    }
    /// <summary>
    /// Converts API detail or validation errors into an HTTP exception retaining the original failure
    /// status.
    /// </summary>
    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode) return;
        ApiProblem? problem = null;
        try { problem = await response.Content.ReadFromJsonAsync<ApiProblem>(cancellationToken); }
        catch (System.Text.Json.JsonException) { }
        throw new HttpRequestException(problem?.Detail ?? problem?.Errors?.Values.SelectMany(v => v).FirstOrDefault()
            ?? "The schedule could not be loaded. Check that the API is running and the updated database has been published.", null, response.StatusCode);
    }
    /// <summary>
    /// Error detail and model-validation messages decoded from an API problem response.
    /// </summary>
    private sealed record ApiProblem(string? Detail, Dictionary<string, string[]>? Errors);
    /// <summary>
    /// Optional warning returned after requesting a bank-holiday cache refresh.
    /// </summary>
    private sealed record RefreshResult(string? Warning);
}
