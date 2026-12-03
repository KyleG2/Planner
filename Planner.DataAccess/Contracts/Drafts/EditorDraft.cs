// Recoverable structural drafts are private documents, never active routine/list rows.
using System.Text.Json;

namespace Planner.DataAccess.Contracts.Drafts;

/// <summary>Versioned draft and immutable baseline returned by the owner-scoped SQL boundary.</summary>
public sealed record EditorDraft(Guid Id, string Kind, int? SourceId, string State, JsonElement Original,
    JsonElement Working, string Version, int? ResultId);
