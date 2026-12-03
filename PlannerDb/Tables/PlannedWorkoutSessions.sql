-- Retained owner-scoped planning records; source deletion never cascades into history.
CREATE TABLE [Planning].[PlannedWorkoutSessions]
(
[OwnerId] UNIQUEIDENTIFIER NOT NULL DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
[SessionHash] BINARY(32) NOT NULL,[SessionKey] NVARCHAR(1000) NOT NULL,[Date] DATE NOT NULL,[RoutineId] INT NOT NULL,[WorkoutId] INT NULL,
CONSTRAINT [PK_PlannedWorkoutSessions] PRIMARY KEY ([OwnerId],[SessionHash])
);
