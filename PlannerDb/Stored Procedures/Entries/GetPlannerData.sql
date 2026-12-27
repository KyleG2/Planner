-- PlannerDb/Stored Procedures/Entries/GetPlannerData.sql
-- PlannerEntryRepository JSON read boundary for definitions, calendar context and sparse occurrence
-- progress. This read also prunes superseded checks under the graph lock; opening a calendar does
-- not create future occurrence rows.

CREATE PROCEDURE [Planning].[GetPlannerData] @Id INT=NULL
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        IF @Id IS NOT NULL AND NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntries] WHERE Id=@Id) THROW 51603,'This entry no longer exists.',1;
        DECLARE @Now DATETIME2=CONVERT(DATETIME2,SYSDATETIMEOFFSET() AT TIME ZONE 'GMT Standard Time');
        -- Retain known outcomes before ordinary occurrence reads prune superseded progress.
        INSERT [Planning].[PlanHistoryProgress](Kind,Id,Origin,PathHash,Path,IsCompleted,CompletedAtUtc)
        SELECT p.Kind,p.Id,p.Origin,HASHBYTES('SHA2_256',p.Path),p.Path,1,p.CompletedAtUtc
        FROM [Planning].[PlanCompletions]p
        WHERE NOT EXISTS(SELECT 1 FROM [Planning].[PlanHistoryProgress]h WHERE h.Kind=p.Kind AND h.Id=p.Id AND h.Origin=p.Origin AND h.PathHash=HASHBYTES('SHA2_256',p.Path));
        -- Only ticked items need rows. Superseded progress is discarded lazily,
        -- so opening a calendar never materialises years of occurrences.
        DELETE p FROM [Planning].[PlannerEntryProgress] p JOIN [Planning].[PlannerEntries] e ON e.Id=p.EntryId
        WHERE (@Id IS NULL OR e.Id=@Id) AND (p.[Date]<=e.CompletedThroughDate OR p.[Date]<[PlanningInternal].[LatestEntryOccurrence](e.Id,@Now));
        DELETE p FROM [Planning].[PlanCompletions] p JOIN [Planning].[PlannerEntries] e ON e.Id=p.Id
        WHERE p.Kind='E' AND e.[Type] IN ('R','T') AND e.IsScheduled=1 AND (@Id IS NULL OR e.Id=@Id)
            AND p.Origin<[PlanningInternal].[LatestEntryOccurrence](e.Id,@Now);
        SELECT (
            SELECT JSON_QUERY((SELECT s.BankHolidaysAreDaysOff,s.BankHolidayRegion,s.WorkWeekMask,s.Version,
                (SELECT LastSuccessUtc FROM [Planning].[BankHolidaySync] WHERE Id=1) BankHolidaysLastUpdatedUtc,
                (SELECT MAX(YEAR([Date])) FROM [Planning].[BankHolidays] WHERE Region=s.BankHolidayRegion) BankHolidayThroughYear
                FROM [Planning].[PlannerSettings] s WHERE Id=1 FOR JSON PATH,WITHOUT_ARRAY_WRAPPER,INCLUDE_NULL_VALUES)) Settings,
            JSON_QUERY(COALESCE((SELECT [Date],ManualHoliday,WorkdayOverride FROM [Planning].[CalendarDayOverrides] FOR JSON PATH,INCLUDE_NULL_VALUES),N'[]')) DayOverrides,
            JSON_QUERY(COALESCE((SELECT b.[Date],b.[Name] FROM [Planning].[BankHolidays] b JOIN [Planning].[PlannerSettings] s ON s.BankHolidayRegion=b.Region FOR JSON PATH),N'[]')) BankHolidays,
            JSON_QUERY(COALESCE((SELECT e.*,
                JSON_QUERY(COALESCE((SELECT Id,[Text],Position,IsChecked,CompletedAtUtc FROM [Planning].[PlannerEntryItems] WHERE EntryId=e.Id ORDER BY Position FOR JSON PATH),N'[]')) Items,
                JSON_QUERY(COALESCE((SELECT Weekday,[Start],[End] FROM [Planning].[PlannerEntryTimes] WHERE EntryId=e.Id ORDER BY Weekday FOR JSON PATH,INCLUDE_NULL_VALUES),N'[]')) Times,
                JSON_QUERY(COALESCE((SELECT [Date],IsIncluded,OverrideTime,CONVERT(CHAR(5),[Time],108) [Time],CONVERT(CHAR(5),[EndTime],108) EndTime FROM [Planning].[PlannerEntryDates] WHERE EntryId=e.Id ORDER BY [Date] FOR JSON PATH),N'[]')) Dates,
                JSON_QUERY(COALESCE((SELECT [Date],ItemId,CompletedAtUtc FROM [Planning].[PlannerEntryProgress] WHERE EntryId=e.Id FOR JSON PATH),N'[]')) Progress,
                JSON_QUERY(COALESCE((SELECT [Date],IsFulfilled FROM [Planning].[EntryOutcomes] WHERE EntryId=e.Id FOR JSON PATH),N'[]')) Outcomes
                FROM [Planning].[PlannerEntries] e WHERE @Id IS NULL OR e.Id=@Id ORDER BY e.ModifiedOnUtc DESC,e.Id DESC FOR JSON PATH,INCLUDE_NULL_VALUES),N'[]')) Entries
            FOR JSON PATH,WITHOUT_ARRAY_WRAPPER,INCLUDE_NULL_VALUES
        );
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;

