// Planner App/Clients/PlannerJsonClient.cs
// MVC-to-API HTTP boundary. Sends JSON requests from MVC to the API and preserves problem details
// and HTTP failure status for browser-facing controllers.

using System.Text.Json;

namespace Planner_App.Clients;

/// <summary>
/// Sends JSON requests from MVC to the API and preserves problem details and HTTP failure status for
/// browser-facing controllers.
/// </summary>
public sealed class PlannerJsonClient(HttpClient client)
{
    /// <summary>
    /// Issues a JSON GET or POST and converts API problem details into a status-preserving HTTP
    /// exception.
    /// </summary>
    public async Task<JsonElement> SendAsync(string path, JsonElement? input, CancellationToken token)
    {
        using var response = input.HasValue ? await client.PostAsJsonAsync(path, input.Value, token) : await client.GetAsync(path, token);
        JsonElement data = default;
        try { data = await response.Content.ReadFromJsonAsync<JsonElement>(token); }
        catch (JsonException) when (!response.IsSuccessStatusCode) { }
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException(data.ValueKind == JsonValueKind.Object && data.TryGetProperty("detail", out var detail) ? detail.GetString() : "The request could not be completed. Reload before trying again.", null, response.StatusCode);
        return data;
    }
}
