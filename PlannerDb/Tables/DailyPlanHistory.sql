-- Retained owner-scoped planning records; source deletion never cascades into history.
CREATE TABLE [Planning].[DailyPlanHistory]
(
[OwnerId] UNIQUEIDENTIFIER NOT NULL DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
[Date] DATE NOT NULL,[Content] NVARCHAR(MAX) NOT NULL,[CapturedAtUtc] DATETIME2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
CONSTRAINT [PK_DailyPlanHistory] PRIMARY KEY ([OwnerId],[Date]),CONSTRAINT [CK_DailyPlanHistory_Json] CHECK(ISJSON([Content])=1)
);
