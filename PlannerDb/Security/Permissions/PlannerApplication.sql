/*
Purpose:
    Keeps complex commands behind procedures and permits the reviewed EF query/draft slice.
Security model:
    The role may execute public Planning procedures and use the reorder TVP, but
    direct access is limited below. RLS remains active on every owned table.
    Removing the old schema DENY is necessary: object GRANT cannot override it.
*/
GRANT EXECUTE ON SCHEMA::[Planning] TO [PlannerApplication];
GO

GRANT REFERENCES ON TYPE::[Planning].[ItemPositionList] TO [PlannerApplication];
GO

GRANT REFERENCES ON TYPE::[Planning].[CalendarDateChanges] TO [PlannerApplication];
GO
GRANT REFERENCES ON TYPE::[Planning].[BankHolidayList] TO [PlannerApplication];
GO
GRANT REFERENCES ON TYPE::[Planning].[WorkoutItemList] TO [PlannerApplication];
GO
GRANT REFERENCES ON TYPE::[Planning].[WorkoutSetList] TO [PlannerApplication];
GO
GRANT REFERENCES ON TYPE::[Planning].[IdList] TO [PlannerApplication];
GO

-- The upgrade/predeployment script removes the former schema DENY before applying these grants.
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[AppointmentTransfers] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[BankHolidaySync] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[BankHolidays] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[CalendarDayOverrides] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[CardioSessions] TO [PlannerApplication];
GO
GRANT SELECT ON OBJECT::[Planning].[ContainerItems] TO [PlannerApplication];
GO
DENY INSERT, UPDATE, DELETE ON OBJECT::[Planning].[ContainerItems] TO [PlannerApplication];
GO
GRANT SELECT ON OBJECT::[Planning].[Containers] TO [PlannerApplication];
GO
DENY INSERT, UPDATE, DELETE ON OBJECT::[Planning].[Containers] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[DailyPlanHistory] TO [PlannerApplication];
GO
GRANT SELECT ON OBJECT::[Planning].[EditorDrafts] TO [PlannerApplication];
GO
GRANT INSERT ON OBJECT::[Planning].[EditorDrafts] TO [PlannerApplication];
GO
GRANT UPDATE ON OBJECT::[Planning].[EditorDrafts] ([Working],[State],[UpdatedOnUtc]) TO [PlannerApplication];
GO
DENY DELETE ON OBJECT::[Planning].[EditorDrafts] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[EntryOutcomes] TO [PlannerApplication];
GO
GRANT SELECT ON OBJECT::[Planning].[Exercises] TO [PlannerApplication];
GO
DENY INSERT, UPDATE, DELETE ON OBJECT::[Planning].[Exercises] TO [PlannerApplication];
GO
GRANT SELECT ON OBJECT::[Planning].[GymRoutineItems] TO [PlannerApplication];
GO
DENY INSERT, UPDATE, DELETE ON OBJECT::[Planning].[GymRoutineItems] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[HabitBooks] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[HabitRecords] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[PermanentListDates] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[PlanCompletions] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[PlanHistoryProgress] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[PlanTimings] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[PlannedWorkoutSessions] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[PlannerEntries] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[PlannerEntryDates] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[PlannerEntryItems] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[PlannerEntryProgress] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[PlannerEntryTimes] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[PlannerSettings] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[RetiredPlanSources] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[RoutineDateOverrides] TO [PlannerApplication];
GO
GRANT SELECT ON OBJECT::[Planning].[RoutineItems] TO [PlannerApplication];
GO
DENY INSERT, UPDATE, DELETE ON OBJECT::[Planning].[RoutineItems] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[RoutineSchedules] TO [PlannerApplication];
GO
GRANT SELECT ON OBJECT::[Planning].[RoutineTypes] TO [PlannerApplication];
GO
DENY INSERT, UPDATE, DELETE ON OBJECT::[Planning].[RoutineTypes] TO [PlannerApplication];
GO
GRANT SELECT ON OBJECT::[Planning].[Routines] TO [PlannerApplication];
GO
DENY INSERT, UPDATE, DELETE ON OBJECT::[Planning].[Routines] TO [PlannerApplication];
GO
GRANT SELECT ON OBJECT::[Planning].[Steps] TO [PlannerApplication];
GO
DENY INSERT, UPDATE, DELETE ON OBJECT::[Planning].[Steps] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[WorkoutItems] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[WorkoutSets] TO [PlannerApplication];
GO
DENY SELECT, INSERT, UPDATE, DELETE ON OBJECT::[Planning].[Workouts] TO [PlannerApplication];
GO
