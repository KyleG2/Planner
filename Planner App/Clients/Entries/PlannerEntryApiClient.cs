// Planner App/Clients/Entries/PlannerEntryApiClient.cs
// MVC-to-API HTTP boundary. Forwards entry queries and writes, including empty write responses,
// between MVC and the entry API.

using System.Text.Json;

namespace Planner_App.Clients.Entries;

// MVC passes JSON contracts through to the browser; validation belongs to the API.
/// <summary>
/// Forwards entry queries and writes, including empty write responses, between MVC and the entry API.
/// </summary>
public sealed class PlannerEntryApiClient(HttpClient client)
{
    /// <summary>
    /// Fetches an entry API resource and requires a JSON response for browser-side rendering.
    /// </summary>
    public async Task<JsonElement> GetAsync(string path, CancellationToken token)
    {
        using var response = await client.GetAsync("api/entries" + path, token);
        return await Read(response, token) ?? throw new InvalidDataException("No planner data returned.");
    }
    /// <summary>
    /// Forwards an entry JSON write and permits a successful empty response for actions without a
    /// result body.
    /// </summary>
    public async Task<JsonElement?> PostAsync(string path, JsonElement body, CancellationToken token)
    {
        using var response = await client.PostAsJsonAsync("api/entries" + path, body, token);
        return await Read(response, token);
    }
    /// <summary>
    /// Preserves API failure details/status and handles a successful 204 without trying to
    /// deserialize it.
    /// </summary>
    private static async Task<JsonElement?> Read(HttpResponseMessage response, CancellationToken token)
    {
        if (response.StatusCode == System.Net.HttpStatusCode.NoContent) return null;
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(token);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(body.TryGetProperty("detail", out var detail) ? detail.GetString() : "The planner request failed.", null, response.StatusCode);
        return body;
    }
}
