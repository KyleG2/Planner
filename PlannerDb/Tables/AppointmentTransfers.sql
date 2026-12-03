-- Retained owner-scoped planning records; source deletion never cascades into history.
CREATE TABLE [Planning].[AppointmentTransfers]
(
[OwnerId] UNIQUEIDENTIFIER NOT NULL DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
[Token] UNIQUEIDENTIFIER NOT NULL,[SourceId] INT NOT NULL,[ResultId] INT NOT NULL,[Request] NVARCHAR(MAX) NOT NULL,
CONSTRAINT [PK_AppointmentTransfers] PRIMARY KEY ([OwnerId],[Token])
);
