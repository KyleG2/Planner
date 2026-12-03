-- Retained known outcomes are independent of source-definition deletion.
CREATE TABLE [Planning].[RetiredPlanSources](
[OwnerId] UNIQUEIDENTIFIER NOT NULL DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
[Kind] CHAR(1) NOT NULL,[Id] INT NOT NULL,[Content] NVARCHAR(MAX) NOT NULL,[CapturedAtUtc] DATETIME2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
CONSTRAINT [PK_RetiredPlanSources] PRIMARY KEY([OwnerId],[Kind],[Id]),CONSTRAINT [CK_RetiredPlanSources_Json] CHECK(ISJSON([Content])=1)
);
