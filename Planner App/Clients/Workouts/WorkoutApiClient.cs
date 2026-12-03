// Planner App/Clients/Workouts/WorkoutApiClient.cs
// MVC-to-API HTTP boundary. Translates MVC workout requests and API JSON responses for logging,
// exercise selection and history.

using Planner_App.Models.Workouts;

namespace Planner_App.Clients.Workouts;

/// <summary>
/// Translates MVC workout requests and API JSON responses for logging, exercise selection and
/// history.
/// </summary>
public sealed class WorkoutApiClient(HttpClient client)
{
    /// <summary>
    /// Deserializes a typed success response or raises an HTTP exception containing API problem
    /// details.
    /// </summary>
    private async Task<T> Read<T>(HttpResponseMessage response, CancellationToken token)
    {
        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                ApiProblem? problem = null;
                try { problem = await response.Content.ReadFromJsonAsync<ApiProblem>(token); } catch (System.Text.Json.JsonException) { }
                throw new HttpRequestException(problem?.Detail ?? problem?.Errors?.Values.SelectMany(e => e).FirstOrDefault() ?? "The workout service could not complete the request. Reload before trying again.", null, response.StatusCode);
            }
            return await response.Content.ReadFromJsonAsync<T>(token) ?? throw new HttpRequestException("The workout service returned no data.");
        }
    }
    /// <summary>
    /// Posts the displayed version and returns the API's deletion acknowledgement.
    /// </summary>
    public async Task<object> DeleteAsync(int id, string expectedVersion, CancellationToken token)
        => await Read<object>(await client.PostAsJsonAsync($"api/workouts/{id}/delete", new { expectedVersion }, token), token);
    /// <summary>
    /// Loads exercise and gym-routine selector choices for strength logging.
    /// </summary>
    public async Task<WorkoutOptions> OptionsAsync(CancellationToken token) => await Read<WorkoutOptions>(await client.GetAsync("api/workouts/options", token), token);
    /// <summary>
    /// Creates or resolves a catalogue exercise and returns its acknowledged identity.
    /// </summary>
    public async Task<CreatedExercise> CreateExerciseAsync(string name, CancellationToken token) => await Read<CreatedExercise>(await client.PostAsJsonAsync("api/workouts/exercises", new { name }, token), token);
    /// <summary>
    /// Starts or recovers a workout using the caller's creation token and optional template source.
    /// </summary>
    public async Task<CreatedWorkout> CreateAsync(CreateWorkoutRequest request, CancellationToken token) => await Read<CreatedWorkout>(await client.PostAsJsonAsync("api/workouts", request, token), token);
    /// <summary>
    /// Loads the workout snapshot and local time fields expected by the log page.
    /// </summary>
    public async Task<WorkoutView> GetAsync(int id, CancellationToken token) => await Read<WorkoutView>(await client.GetAsync($"api/workouts/{id}", token), token);
    /// <summary>
    /// Posts a complete versioned workout snapshot and reads the new version and acknowledged times.
    /// </summary>
    public async Task<SavedWorkout> SaveAsync(int id, SaveWorkoutRequest request, CancellationToken token) => await Read<SavedWorkout>(await client.PostAsJsonAsync($"api/workouts/{id}", request, token), token);
    /// <summary>
    /// Encodes a title filter and reads a page of previous workout summaries.
    /// </summary>
    public async Task<WorkoutSearch> SearchAsync(string? name, int page, CancellationToken token) => await Read<WorkoutSearch>(await client.GetAsync($"api/workouts?name={Uri.EscapeDataString(name ?? "")}&page={page}", token), token);
    /// <summary>
    /// Builds the exercise/routine query and reads the server-selected comparison page.
    /// </summary>
    public async Task<WorkoutHistory> HistoryAsync(int[]? exerciseIds, int? routineId, int? page, CancellationToken token)
    {
        var query = new List<string>();
        foreach (var id in exerciseIds ?? []) query.Add($"exerciseIds={id}");
        if (routineId.HasValue) query.Add($"routineId={routineId}"); if (page.HasValue) query.Add($"page={page}");
        return await Read<WorkoutHistory>(await client.GetAsync("api/workouts/history?" + string.Join('&', query), token), token);
    }
    /// <summary>
    /// Error detail and model-validation messages decoded from an API problem response.
    /// </summary>
    private sealed record ApiProblem(string? Detail, Dictionary<string, string[]>? Errors);
}
