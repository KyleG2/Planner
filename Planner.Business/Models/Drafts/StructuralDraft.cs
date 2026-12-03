using Planner.Business.Models.Plans;
using Planner.DataAccess.Contracts.Entries;

namespace Planner.Business.Models.Drafts;

/// <summary>Editable definition, provisional placement identities and trusted reference snapshots.</summary>
public sealed class StructuralDraft
{
    public string Title { get; set; } = "";
    public string Type { get; set; } = "Regular";
    public int? Start { get; set; }
    public AssignmentSchedule? Schedule { get; set; }
    public EntryDefinition? Entry { get; set; }
    public PlannerEntryData? SavedEntry { get; set; }
    public List<DraftNode> Nodes { get; set; } = [];
    public Dictionary<int,DraftReference> References { get; set; } = [];
    public List<DraftCopySource> CopySources { get; set; } = [];
}

/// <summary>Owned placement; existing keys retain identity, new GUID keys remain provisional until publish.</summary>
public sealed class DraftNode
{
    public string Key { get; set; } = "n"+Guid.NewGuid().ToString("D");
    public string Kind { get; set; } = "Step";
    public string Title { get; set; } = "";
    public int? ContainerId { get; set; }
    public int? ReferenceId { get; set; }
    public int? Start { get; set; }
    public Guid? CopiedFromDraftId { get; set; }
    public string? CopiedFromVersion { get; set; }
    public decimal Weight { get; set; }
    public int Sets { get; set; } = 3;
    public int Rest { get; set; } = 60;
    public List<DraftNode> Children { get; set; } = [];
}

/// <summary>Server-captured linked definition and timing versions, rechecked under the publish lock.</summary>
public sealed record DraftReference(string Version, string? TimingVersion, PlanNode Root);

/// <summary>Trusted copy provenance; both the source draft and its active definition are checked at publish.</summary>
public sealed record DraftCopySource(Guid DraftId,string Version);

/// <summary>Idempotent draft creation request; new definitions have no source ID.</summary>
public sealed record BeginStructuralDraft(Guid Id, string Kind, int? SourceId, string? Type, string? Title);
/// <summary>Optimistic draft update or publish request; the active definition is not changed by draft saves.</summary>
public sealed record ChangeStructuralDraft(string Version, StructuralDraft? Document);
