"""Build a synthetic/restored-copy-only rehearsal script; never execute SQL."""
import argparse
import re
from pathlib import Path

root = Path(__file__).resolve().parents[2]
project = root / 'PlannerDb'
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--output', type=Path, required=True)
output = parser.parse_args().output.resolve()
if not output.is_relative_to((root / 'tmp').resolve()):
    raise SystemExit('The rehearsal output must be inside the ignored tmp directory.')
if output.exists():
    raise SystemExit('Draft already exists; do not overwrite.')

parts = [r"""-- REHEARSAL ONLY. THIS SCRIPT REFUSES THE LIVE PERSONAL DATABASE.
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET LOCK_TIMEOUT 30000;
GO
IF DB_NAME()<>N'Planner_Rehearsal_20261207_184500_DemoTest'
 AND DB_NAME() NOT LIKE N'Planner[_]Rehearsal[_]20[0-9][0-9][0-9][0-9][0-9][0-9][_][0-9][0-9][0-9][0-9][0-9][0-9][_]CopyTest'
    THROW 51000,'Unexpected target database.',1;
IF OBJECT_ID(N'Identity.AspNetUsers',N'U') IS NULL OR OBJECT_ID(N'Planning.Routines',N'U') IS NULL
   OR (SELECT COUNT(*) FROM sys.columns c JOIN sys.tables t ON c.object_id=t.object_id
       WHERE SCHEMA_NAME(t.schema_id)=N'Planning' AND c.name=N'OwnerId')<>25
   OR (SELECT COUNT(*) FROM sys.security_predicates WHERE object_id=OBJECT_ID(N'PlanningInternal.OwnerPolicy'))<>75
   OR NOT EXISTS(SELECT 1 FROM sys.security_policies WHERE object_id=OBJECT_ID(N'PlanningInternal.OwnerPolicy') AND is_enabled=1)
    THROW 51000,'Unexpected pre-migration schema.',1;
IF OBJECT_ID(N'PlanningInternal.DemoSessions',N'U') IS NOT NULL
   OR OBJECT_ID(N'Planning.EditorDrafts',N'U') IS NOT NULL
   OR OBJECT_ID(N'Planning.DailyPlanHistory',N'U') IS NOT NULL
   OR COL_LENGTH(N'Planning.Routines',N'ScheduleOptions') IS NOT NULL
    THROW 51000,'A later schema or partial migration already exists.',1;
GO
"""]

def append_source(path, replace=None):
    value = (project / path).read_text(encoding='utf-8-sig')
    if replace:
        value, changed = re.subn(replace[0], replace[1], value, count=1, flags=re.IGNORECASE)
        if changed != 1:
            raise SystemExit('Expected declaration not found in ' + str(path))
    parts.append(value + '\nGO\n')

append_source('Migrations/20261119-RoutineIntervals.sql')
parts.append("""
ALTER TABLE [Planning].[Routines] ADD [ScheduleOptions] NVARCHAR(MAX) NULL, [RuleFrom] DATE NULL;
ALTER TABLE [Planning].[PlannerEntries] ADD [ScheduleOptions] NVARCHAR(MAX) NULL, [RuleFrom] DATE NULL;
ALTER TABLE [Planning].[PlannerEntryDates] ADD [OverrideTime] BIT NOT NULL DEFAULT 0, [Time] TIME(0) NULL;
ALTER TABLE [Planning].[RoutineDateOverrides] ADD [OverrideTime] BIT NOT NULL DEFAULT 0, [Time] TIME(0) NULL;
GO
""")
for name in ('DailyPlanHistory','PlannedWorkoutSessions','PermanentListDates','AppointmentTransfers',
             'PlanHistoryProgress','RetiredPlanSources','EditorDrafts','DemoSessions'):
    append_source('Tables/' + name + '.sql')

# The original schema-bound predicate must be detached before it can be replaced. The migration
# runner executes every batch and the final isolation check in a single transaction.
parts.append('DROP SECURITY POLICY [PlanningInternal].[OwnerPolicy];\nGO\n')
append_source('Security/OwnerPredicate.sql', (r'\bCREATE\s+FUNCTION\b', 'CREATE OR ALTER FUNCTION'))
for name in ('OwnerPolicy','PlanHistoryOwnerPolicy','EditorDraftOwnerPolicy'):
    append_source('Security/' + name + '.sql')
for name in ('AssignmentMatches','EntryOccursOn','LatestEntryOccurrence'):
    append_source('Functions/' + name + '.sql', (r'\bCREATE\s+FUNCTION\b', 'CREATE OR ALTER FUNCTION'))

procedures = (
    'Entries/ApplyPlannerEntryAction','Schedule/ApplyScheduleEdit','Workouts/CardioSession',
    'Plans/CheckPlanItem','Workouts/CreateExercise','Workouts/CreateWorkout','Routines/DeleteRoutine',
    'Workouts/DeleteWorkout','Entries/GetPlannerData','Plans/GetPlanState','Schedule/GetScheduleData',
    'Workouts/GetWorkout','Workouts/GetWorkoutHistory','Workouts/GetWorkoutOptions','Habits/HabitState',
    'Plans/OpenPlanWorkout','Habits/SaveHabitBook','Entries/SavePlannerEntry','Plans/SavePlanTiming',
    'Workouts/SaveWorkout','Workouts/SearchCardio','Workouts/SearchWorkouts','Habits/SetHabitRecord',
    'Plans/CleanupDemo','Drafts/EditorDraft','Drafts/EditorDraftSource','Drafts/LockPlanningGraph',
    'Plans/PlanFeatures','Plans/StartDemo','Plans/ArchivePlanSource','Drafts/CommitStructuralDraft',
    'Internal/DemoSession','Internal/PurgeDemoOwner','Plans/ReadAssignment','Plans/RecordHistoricalProgress',
    'Plans/SaveAssignment','Internal/SeedDemoOwner','Internal/SetDemoContext',
)
for name in procedures:
    append_source(Path('Stored Procedures') / (name + '.sql'), (r'\bCREATE\s+PROCEDURE\b', 'CREATE OR ALTER PROCEDURE'))
parts.append('REVOKE SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[Planning] FROM [PlannerApplication];\nGO\n')
append_source('Security/Permissions/PlannerApplication.sql')
append_source('Security/Permissions/DemoApplication.sql')
parts.append("""IF (SELECT COUNT(*) FROM sys.security_predicates WHERE object_id=OBJECT_ID(N'PlanningInternal.OwnerPolicy'))<>75
 OR (SELECT COUNT(*) FROM sys.security_predicates WHERE object_id=OBJECT_ID(N'PlanningInternal.PlanHistoryOwnerPolicy'))<>18
 OR (SELECT COUNT(*) FROM sys.security_predicates WHERE object_id=OBJECT_ID(N'PlanningInternal.EditorDraftOwnerPolicy'))<>3
 THROW 51000,'Updated owner security is incomplete.',1;
GO
""")
with output.open('x',encoding='utf-8',newline='\n') as stream:
    stream.write('\n'.join(parts))
print('Draft written for isolated rehearsal:', output)
