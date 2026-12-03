// EF mappings are deliberately separate from Identity and API DTOs. SQL remains schema authority.
namespace Planner.DataAccess.EntityFramework;

/// <summary>Planning rows with account ownership enforced by EF and SQL row-level security.</summary>
public abstract class OwnedPlanningRow { public Guid OwnerId {get;set;} }
public sealed class EditorDraftRow:OwnedPlanningRow
{
    public Guid Id {get;set;}
    public string Kind {get;set;}="R";
    public int? SourceId {get;set;}
    public string State {get;set;}="Open";
    public string Original {get;set;}="{}";
    public string Working {get;set;}="{}";
    public byte[]? SourceVersion {get;set;}
    public byte[]? TimingVersion {get;set;}
    public byte[]? CalendarVersion {get;set;}
    public int? ResultId {get;set;}
    public DateTime UpdatedOnUtc {get;set;}
    public byte[] Version {get;set;}=[];
}
public sealed class RoutineRow:OwnedPlanningRow
{
    public int Id {get;set;}
    public string Name {get;set;}="";
    public DateTime CreatedOn {get;set;}
    public DateTime? ModifiedOn {get;set;}
    public int TypeId {get;set;}
    public byte[] Version {get;set;}=[];
}
public sealed class RoutineTypeRow {public int Id {get;set;}public string Code {get;set;}="";}
public sealed class RoutinePlacementRow:OwnedPlanningRow
{
    public int Id {get;set;}
    public int ParentRoutineId {get;set;}
    public int? ContainerId {get;set;}
    public int? StepId {get;set;}
    public int? ReferencedRoutineId {get;set;}
    public int Position {get;set;}
}
public sealed class ContainerPlacementRow:OwnedPlanningRow
{
    public int Id {get;set;}
    public int ParentContainerId {get;set;}
    public int? ContainerId {get;set;}
    public int? StepId {get;set;}
    public int? ReferencedRoutineId {get;set;}
    public int Position {get;set;}
}
public sealed class ContainerRow:OwnedPlanningRow {public int Id {get;set;}public string Name {get;set;}="";}
public sealed class StepRow:OwnedPlanningRow {public int Id {get;set;}public string Text {get;set;}="";}
public sealed class ExerciseRow:OwnedPlanningRow {public int Id {get;set;}public string Name {get;set;}="";}
public sealed class GymItemRow:OwnedPlanningRow
{
    public int Id {get;set;}
    public int RoutineId {get;set;}
    public int ExerciseId {get;set;}
    public decimal Weight {get;set;}
    public int Sets {get;set;}
    public int RestAfterSets {get;set;}
    public int Position {get;set;}
}
