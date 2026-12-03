/* Cache the authoritative feed, retaining historical dates older than its
   rolling window. Manual holidays live in a different table and are untouched. */
CREATE PROCEDURE [Planning].[ReplaceBankHolidays]
    @Holidays [Planning].[BankHolidayList] READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF (SELECT COUNT(DISTINCT [Region]) FROM @Holidays) <> 3
        OR EXISTS (SELECT 1 FROM @Holidays WHERE [Region] NOT IN (N'england-and-wales', N'scotland', N'northern-ireland') OR LEN(LTRIM(RTRIM([Name]))) = 0)
        THROW 51300, 'The bank holiday feed is incomplete.', 1;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];
        DECLARE @Changed BIT = 0;
        DELETE [existing] FROM [Planning].[BankHolidays] AS [existing]
        WHERE [existing].[Date] >= (SELECT MIN([Date]) FROM @Holidays WHERE [Region] = [existing].[Region])
          AND NOT EXISTS (SELECT 1 FROM @Holidays AS [incoming] WHERE [incoming].[Region] = [existing].[Region] AND [incoming].[Date] = [existing].[Date]);
        IF @@ROWCOUNT > 0 SET @Changed = 1;
        UPDATE [existing] SET [Name] = [incoming].[Name]
        FROM [Planning].[BankHolidays] AS [existing] JOIN @Holidays AS [incoming]
            ON [incoming].[Region] = [existing].[Region] AND [incoming].[Date] = [existing].[Date]
        WHERE [existing].[Name] <> [incoming].[Name];
        IF @@ROWCOUNT > 0 SET @Changed = 1;
        INSERT INTO [Planning].[BankHolidays] ([Region], [Date], [Name])
        SELECT [incoming].[Region], [incoming].[Date], [incoming].[Name] FROM @Holidays AS [incoming]
        WHERE NOT EXISTS (SELECT 1 FROM [Planning].[BankHolidays] AS [existing] WHERE [existing].[Region] = [incoming].[Region] AND [existing].[Date] = [incoming].[Date]);
        IF @@ROWCOUNT > 0 SET @Changed = 1;
        UPDATE [Planning].[BankHolidaySync] SET [LastSuccessUtc] = SYSUTCDATETIME() WHERE [Id] = 1;
        IF @@ROWCOUNT = 0 INSERT INTO [Planning].[BankHolidaySync] ([Id], [LastSuccessUtc]) VALUES (1, SYSUTCDATETIME());
        IF @Changed = 1 UPDATE [Planning].[PlannerSettings] SET [WorkWeekMask] = [WorkWeekMask] WHERE [Id] = 1;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
