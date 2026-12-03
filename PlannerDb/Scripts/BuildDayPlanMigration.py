"""Regenerate the standalone, cumulative upgrade from the reviewed SQL sources."""
from pathlib import Path

root = Path(__file__).resolve().parent.parent
parts = ["-- Cumulative upgrade for owner-scoped Planner installations. Back up first.\n",
         (root / "Migrations/20261011-WorkoutRest.sql").read_text(encoding="utf-8")]
for name in ["PlanTimings", "PlanCompletions"]:
    parts.append(f"\nGO\nIF OBJECT_ID(N'Planning.{name}',N'U') IS NULL\n" + (root / f"Tables/{name}.sql").read_text(encoding="utf-8"))
    parts.append(f"""
GO
IF OBJECT_ID(N'PlanningInternal.OwnerPolicy') IS NOT NULL AND NOT EXISTS(SELECT 1 FROM sys.security_predicates WHERE object_id=OBJECT_ID(N'PlanningInternal.OwnerPolicy') AND target_object_id=OBJECT_ID(N'Planning.{name}'))
EXEC(N'ALTER SECURITY POLICY [PlanningInternal].[OwnerPolicy]
ADD FILTER PREDICATE [PlanningInternal].[OwnerPredicate]([OwnerId]) ON [Planning].[{name}],
ADD BLOCK PREDICATE [PlanningInternal].[OwnerPredicate]([OwnerId]) ON [Planning].[{name}] AFTER INSERT,
ADD BLOCK PREDICATE [PlanningInternal].[OwnerPredicate]([OwnerId]) ON [Planning].[{name}] AFTER UPDATE;');
""")
parts.append("""
GO
-- Also accepts databases used to preview the initial version of this upgrade.
IF EXISTS(SELECT 1 FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id
    JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
    WHERE i.object_id=OBJECT_ID(N'Planning.PlanCompletions') AND i.is_primary_key=1 AND c.name=N'OwnerId')
BEGIN
    ALTER TABLE [Planning].[PlanCompletions] DROP CONSTRAINT [PK_PlanCompletions];
    ALTER TABLE [Planning].[PlanCompletions] ADD CONSTRAINT [PK_PlanCompletions] PRIMARY KEY ([Sequence]);
    ALTER TABLE [Planning].[PlanCompletions] ADD CONSTRAINT [UQ_PlanCompletions_Item] UNIQUE NONCLUSTERED ([OwnerId],[Kind],[Id],[Origin],[Path]);
END;
""")
for name in ["PlannerEntryItems", "PlannerEntryProgress", "Workouts"]:
    parts.append(f"\nGO\nIF COL_LENGTH(N'Planning.{name}',N'CompletedAtUtc') IS NULL ALTER TABLE [Planning].[{name}] ADD [CompletedAtUtc] DATETIME2(3) NULL;\n")
files = sorted((root / "Stored Procedures/Plans").glob("*.sql")) + [root / f"Stored Procedures/{p}.sql" for p in [
    "Entries/GetPlannerData", "Entries/SavePlannerEntry", "Entries/ApplyPlannerEntryAction", "Routines/DeleteRoutine",
    "Schedule/GetScheduleData", "Workouts/GetWorkoutHistory", "Workouts/SearchCardio", "Workouts/SaveWorkout"]]
for file in files:
    parts.append("\nGO\n" + file.read_text(encoding="utf-8").replace("CREATE PROCEDURE", "CREATE OR ALTER PROCEDURE", 1))
(root / "Migrations/20261011-DayPlan.sql").write_text("".join(parts) + "\nGO\n", encoding="utf-8")
