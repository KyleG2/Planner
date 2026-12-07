using Microsoft.Data.SqlClient;

namespace Planner.Deployment;

/// <summary>Checks the current private planner's owner isolation before deployment operations.</summary>
public static class SchemaSecurity
{
    /// <summary>Requires each expected owner table to have an enabled filter and both write blocks.</summary>
    public static async Task CheckAsync(SqlConnection connection, SqlTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            DECLARE @expected TABLE (PolicyName sysname NOT NULL, TableName sysname NOT NULL PRIMARY KEY);
            INSERT @expected (PolicyName, TableName) VALUES
              (N'OwnerPolicy',N'PlanTimings'),(N'OwnerPolicy',N'PlanCompletions'),
              (N'OwnerPolicy',N'CalendarDayOverrides'),(N'OwnerPolicy',N'ContainerItems'),
              (N'OwnerPolicy',N'Containers'),(N'OwnerPolicy',N'Exercises'),
              (N'OwnerPolicy',N'GymRoutineItems'),(N'OwnerPolicy',N'PlannerEntries'),
              (N'OwnerPolicy',N'PlannerEntryDates'),(N'OwnerPolicy',N'PlannerEntryItems'),
              (N'OwnerPolicy',N'PlannerEntryProgress'),(N'OwnerPolicy',N'PlannerEntryTimes'),
              (N'OwnerPolicy',N'PlannerSettings'),(N'OwnerPolicy',N'RoutineDateOverrides'),
              (N'OwnerPolicy',N'RoutineItems'),(N'OwnerPolicy',N'RoutineSchedules'),
              (N'OwnerPolicy',N'Routines'),(N'OwnerPolicy',N'Steps'),
              (N'OwnerPolicy',N'WorkoutItems'),(N'OwnerPolicy',N'WorkoutSets'),
              (N'OwnerPolicy',N'Workouts'),(N'OwnerPolicy',N'CardioSessions'),
              (N'OwnerPolicy',N'HabitBooks'),(N'OwnerPolicy',N'HabitRecords'),
              (N'OwnerPolicy',N'EntryOutcomes'),
              (N'PlanHistoryOwnerPolicy',N'DailyPlanHistory'),
              (N'PlanHistoryOwnerPolicy',N'PlannedWorkoutSessions'),
              (N'PlanHistoryOwnerPolicy',N'PermanentListDates'),
              (N'PlanHistoryOwnerPolicy',N'AppointmentTransfers'),
              (N'PlanHistoryOwnerPolicy',N'PlanHistoryProgress'),
              (N'PlanHistoryOwnerPolicy',N'RetiredPlanSources'),
              (N'EditorDraftOwnerPolicy',N'EditorDrafts');

            IF (SELECT COUNT(*) FROM sys.columns c JOIN sys.tables t ON t.object_id=c.object_id
                WHERE SCHEMA_NAME(t.schema_id)=N'Planning' AND c.name=N'OwnerId') <> (SELECT COUNT(*) FROM @expected)
                THROW 51000, 'The private planner owner-table inventory differs from the reviewed schema.', 1;

            IF EXISTS (
                SELECT 1 FROM @expected e
                LEFT JOIN sys.tables t ON t.name=e.TableName AND SCHEMA_NAME(t.schema_id)=N'Planning'
                LEFT JOIN sys.columns c ON c.object_id=t.object_id AND c.name=N'OwnerId'
                LEFT JOIN sys.security_policies p ON p.name=e.PolicyName
                    AND SCHEMA_NAME(p.schema_id)=N'PlanningInternal' AND p.is_enabled=1
                WHERE t.object_id IS NULL OR c.column_id IS NULL OR c.is_nullable<>0
                   OR c.system_type_id<>36 OR p.object_id IS NULL
                   OR (SELECT COUNT(*) FROM sys.security_predicates sp
                       WHERE sp.object_id=p.object_id AND sp.target_object_id=t.object_id
                         AND REPLACE(REPLACE(REPLACE(LOWER(sp.predicate_definition),N'[',N''),N']',N''),N' ',N'')=N'(planninginternal.ownerpredicate(ownerid))'
                         AND ((sp.predicate_type_desc=N'FILTER' AND sp.operation_desc IS NULL)
                           OR (sp.predicate_type_desc=N'BLOCK' AND sp.operation_desc IN (N'AFTER INSERT',N'AFTER UPDATE')))) <> 3
            ) THROW 51000, 'Owner isolation is missing or incomplete on a private table.', 1;
            """;
        await command.ExecuteNonQueryAsync();
    }
}
