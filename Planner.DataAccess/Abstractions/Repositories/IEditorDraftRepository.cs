using Planner.DataAccess.Contracts.Drafts;

namespace Planner.DataAccess.Abstractions.Repositories;

/// <summary>Recoverable draft storage and atomic publish boundary, independent of EF or SQL implementation.</summary>
public interface IEditorDraftRepository
{
    Task<EditorDraft> RunAsync(string action,Guid id,string? kind,int? sourceId,string? version,string? original,string? working,
        byte[]? sourceVersion,byte[]? timingVersion,byte[]? calendarVersion,string? payload,CancellationToken token);
}
