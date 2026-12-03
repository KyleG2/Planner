// Planner App/Clients/Routines/RoutineApiClient.cs
// MVC routine HTTP client and its matching JSON response records. Calls the separate API host and
// preserves validation/conflict details; RoutineDetailsViewModel turns flat results into nested
// Razor content.

using System.Net.Http.Json;

namespace Planner_App.Clients.Routines;

/// <summary>
/// Routine identity, kind and timestamps serialized for cards and library search results.
/// </summary>
public sealed record RoutineSummaryApiResponse(
    int Id,
    string Name,
    string TypeCode,
    DateTime CreatedOnUtc,
    DateTime? ModifiedOnUtc);

/// <summary>
/// One page of routine summaries with the counts needed to render library pagination.
/// </summary>
public sealed record RoutineSearchApiResponse(
    IReadOnlyList<RoutineSummaryApiResponse> Items,
    int PageNumber,
    int PageSize,
    int TotalCount,
    int TotalPages);

/// <summary>
/// Root-level ordered placement targeting exactly one container, step or independent routine
/// reference.
/// </summary>
public sealed record RoutineItemApiResponse(
    int Id,
    int ParentRoutineId,
    int? ContainerId,
    string? ContainerName,
    int? ReferencedRoutineId,
    string? ReferencedRoutineName,
    string? ReferencedRoutineTypeCode,
    int? StepId,
    string? StepText,
    int Position,
    DateTime? ReferencedRoutineCreatedOnUtc,
    DateTime? ReferencedRoutineModifiedOnUtc);

/// <summary>
/// Ordered placement inside an owned container; the placement ID differs from the target content ID.
/// </summary>
public sealed record ContainerItemApiResponse(
    int Id,
    int ParentContainerId,
    int? ContainerId,
    string? ContainerName,
    int? ReferencedRoutineId,
    string? ReferencedRoutineName,
    string? ReferencedRoutineTypeCode,
    int? StepId,
    string? StepText,
    int Position,
    DateTime? ReferencedRoutineCreatedOnUtc,
    DateTime? ReferencedRoutineModifiedOnUtc);

/// <summary>
/// Ordered gym-routine exercise prescription with weight, set count and rest duration in seconds.
/// </summary>
public sealed record GymItemApiResponse(
    int Id,
    int RoutineId,
    string Exercise,
    decimal Weight,
    int Sets,
    int RestAfterSets,
    int Position);

/// <summary>
/// Routine header, flat placement collections and concurrency version used to assemble a full details
/// view.
/// </summary>
public sealed record RoutineGetByIdApiResponse(
    RoutineSummaryApiResponse Routine,
    IReadOnlyList<RoutineItemApiResponse> RoutineItems,
    IReadOnlyList<ContainerItemApiResponse> ContainerItems,
    IReadOnlyList<GymItemApiResponse> GymItems,
    string Version);

/// <summary>
/// Defines MVC's HTTP boundary to the routine API, keeping API-host types out of the website project.
/// </summary>
public sealed class RoutineApiClient : IRoutineApiClient
{
    private readonly HttpClient _httpClient;

    /// <summary>
    /// Posts a new routine definition and returns the acknowledged library ID.
    /// </summary>
    public async Task<int> CreateAsync(string name, string typeCode, CancellationToken cancellationToken = default)
    {
        using var response = await _httpClient.PostAsJsonAsync("api/routines", new { name, typeCode }, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return (await response.Content.ReadFromJsonAsync<CreatedRoutine>(cancellationToken))?.Id
            ?? throw new InvalidDataException("The routine API returned no routine ID.");
    }

    /// <summary>
    /// Posts one editor command with its displayed rowversion and preserves API validation or
    /// conflict details.
    /// </summary>
    public async Task ApplyEditAsync(int id, RoutineEditApiRequest edit, CancellationToken cancellationToken = default)
    {
        using var response = await _httpClient.PostAsJsonAsync($"api/routines/{id}/edits", edit, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    /// <summary>
    /// Decodes API problem details and field errors before raising a routine-specific status-
    /// preserving exception.
    /// </summary>
    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode) return;
        ApiProblem? problem = null;
        try { problem = await response.Content.ReadFromJsonAsync<ApiProblem>(cancellationToken); }
        catch (System.Text.Json.JsonException) { }
        var detail = problem?.Detail ?? problem?.Errors?.Values.SelectMany(messages => messages).FirstOrDefault()
            ?? "The routine service could not complete the request. Please reload and try again.";
        throw new RoutineApiException(detail, response.StatusCode);
    }

    /// <summary>
    /// Identifier acknowledged by the API after routine creation.
    /// </summary>
    private sealed record CreatedRoutine(int Id);
    /// <summary>
    /// Error detail and model-validation messages decoded from an API problem response.
    /// </summary>
    private sealed record ApiProblem(string? Detail, Dictionary<string, string[]>? Errors);

    /// <summary>
    /// Receives the typed HTTP client configured with the API base address and current-request
    /// authentication forwarding.
    /// </summary>
    public RoutineApiClient(HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        _httpClient = httpClient;
    }

    /// <summary>
    /// Encodes optional search filters and loads one page of routine summaries.
    /// </summary>
    public async Task<RoutineSearchApiResponse> SearchAsync(
        string? name,
        string? typeCode,
        int page,
        CancellationToken cancellationToken = default)
    {
        var queryParts = new List<string>
        {
            $"page={page}"
        };

        if (!string.IsNullOrWhiteSpace(name))
        {
            queryParts.Add($"name={Uri.EscapeDataString(name)}");
        }

        if (!string.IsNullOrWhiteSpace(typeCode))
        {
            queryParts.Add($"type={Uri.EscapeDataString(typeCode)}");
        }

        var requestUri = $"api/routines?{string.Join('&', queryParts)}";

        using var response = await _httpClient.GetAsync(
            requestUri,
            cancellationToken);

        await EnsureSuccessAsync(response, cancellationToken);

        return await response.Content.ReadFromJsonAsync<RoutineSearchApiResponse>(
            cancellationToken)
            ?? throw new InvalidDataException(
                "The routine API returned an empty search response.");
    }

    /// <summary>
    /// Loads the full routine contract, retaining the rowversion and flat placements needed by MVC's
    /// nested view model.
    /// </summary>
    public async Task<RoutineGetByIdApiResponse> GetByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        using var response = await _httpClient.GetAsync(
            $"api/routines/{id}",
            cancellationToken);

        await EnsureSuccessAsync(response, cancellationToken);

        return await response.Content.ReadFromJsonAsync<RoutineGetByIdApiResponse>(
            cancellationToken)
            ?? throw new InvalidDataException(
                "The routine API returned an empty routine summary.");
    }
}
