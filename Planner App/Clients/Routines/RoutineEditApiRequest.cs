// Planner App/Clients/Routines/RoutineEditApiRequest.cs
// MVC-side routine command and API failure types. Mirrors the API edit contract while keeping the
// website independent of the API project; ExpectedVersion is the displayed Base64 rowversion.

namespace Planner_App.Clients.Routines;

/// <summary>
/// Routine editor command carrying placement identifiers, optional action values and the expected
/// Base64 rowversion.
/// </summary>
public sealed record RoutineEditApiRequest(
    string Action, string ExpectedVersion, int? ParentContainerId = null,
    int? ItemId = null, string? Kind = null, string? Value = null,
    int? Position = null, int? SourceId = null, int[]? Order = null,
    decimal? Weight = null, int? Sets = null, int? RestAfterSets = null);

/// <summary>
/// API-reported routine failure with a usable message and HTTP status, distinct from an unconfirmed
/// transport failure.
/// </summary>
public sealed class RoutineApiException(string message, System.Net.HttpStatusCode statusCode)
    : HttpRequestException(message, null, statusCode);
