-- PlannerDb/Stored Procedures/Entries/ApplyPlannerEntryAction.sql
-- Atomic dated progress, attendance, reuse, date override and deletion commands. Entry/calendar
-- versions and the graph lock protect completion cutoffs, frozen snapshots and schedule changes
-- from stale clients.

CREATE PROCEDURE [Planning].[ApplyPlannerEntryAction]
    @Id INT,@ExpectedVersion BINARY(8),@CalendarVersion BINARY(8),@Action NVARCHAR(30),
    @Date DATE=NULL,@ItemId UNIQUEIDENTIFIER=NULL,@Selected BIT=NULL
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        DECLARE @Type CHAR(1),@Version BINARY(8),@Scheduled BIT,@Recurring BIT,@Completed DATETIME2(3),@Through DATE,@Fixed DATE;
        SELECT @Type=[Type],@Version=Version,@Scheduled=IsScheduled,@Recurring=IsRecurring,@Completed=CompletedAtUtc,@Through=CompletedThroughDate,@Fixed=[Date]
        FROM [Planning].[PlannerEntries] WHERE Id=@Id;
        IF @Version IS NULL THROW 51603,'This entry no longer exists.',1;
        IF @ExpectedVersion IS NULL OR @ExpectedVersion<>@Version OR @CalendarVersion IS NULL OR @CalendarVersion<>(SELECT Version FROM [Planning].[PlannerSettings] WHERE Id=1)
            THROW 51601,'This entry or the calendar changed. Reload before saving.',1;
        DECLARE @Now DATETIME2=CONVERT(DATETIME2,SYSDATETIMEOFFSET() AT TIME ZONE 'GMT Standard Time'),@Today DATE,@Max DATE,@Latest DATE;
        SET @Today=CONVERT(DATE,@Now); SET @Max=EOMONTH(DATEADD(MONTH,24,@Today));
        SET @Latest=[PlanningInternal].[LatestEntryOccurrence](@Id,@Now);
        IF @Action IN ('Check','Complete')
        BEGIN
            IF @Type='A' THROW 51600,'Appointments finish automatically.',1;
            IF @Type='T' AND @Scheduled=0 THROW 51600,'Schedule this task before completing an occurrence.',1;
            IF @Type IN ('R','T') AND @Scheduled=1
            BEGIN
                IF @Date IS NULL OR @Date>@Max OR [PlanningInternal].[EntryOccursOn](@Id,@Date)=0 THROW 51600,'Choose a scheduled occurrence.',1;
                IF @Date<@Latest OR @Date<=@Through THROW 51602,'This occurrence is inactive and locked.',1;
            END
            ELSE IF @Completed IS NOT NULL AND @Type<>'P' THROW 51602,'This to-do is complete and locked.',1;
            IF @Action='Check'
            BEGIN
                IF @Type NOT IN ('O','R','P') OR @Selected IS NULL OR NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntryItems] WHERE EntryId=@Id AND Id=@ItemId)
                    THROW 51600,'Choose a list item.',1;
                IF @Type='R' AND @Scheduled=1
                BEGIN
                    IF @Selected=1 AND NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntryItems] i WHERE EntryId=@Id AND Id<>@ItemId
                        AND NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntryProgress] p WHERE p.EntryId=@Id AND p.[Date]=@Date AND p.ItemId=i.Id))
                        THROW 51600,'Confirm completion of the whole list.',1;
                    DELETE FROM [Planning].[PlannerEntryProgress] WHERE EntryId=@Id AND [Date]=@Date AND ItemId=@ItemId;
                    IF @Selected=1 INSERT [Planning].[PlannerEntryProgress] ([EntryId],[Date],[ItemId],[CompletedAtUtc]) VALUES(@Id,@Date,@ItemId,SYSUTCDATETIME());
                END
                ELSE
                BEGIN
                    IF @Type<>'P' AND @Selected=1 AND NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntryItems] WHERE EntryId=@Id AND Id<>@ItemId AND IsChecked=0)
                        THROW 51600,'Confirm completion of the whole list.',1;
                    UPDATE [Planning].[PlannerEntryItems] SET IsChecked=@Selected,CompletedAtUtc=CASE WHEN @Selected=1 THEN COALESCE(CompletedAtUtc,SYSUTCDATETIME()) END WHERE EntryId=@Id AND Id=@ItemId;
                END;
            END
            ELSE
            BEGIN
                IF @Type='P' THROW 51600,'Tick permanent list items individually.',1;
                IF @Type IN ('O','R') AND NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntryItems] WHERE EntryId=@Id) THROW 51600,'Add an item before completing this list.',1;
                IF @Type IN ('R','T') AND @Scheduled=1
                BEGIN
                    DELETE [Planning].[EntryOutcomes] WHERE EntryId=@Id AND [Date]=@Date;
                    INSERT [Planning].[EntryOutcomes](EntryId,[Date],IsFulfilled) VALUES(@Id,@Date,1);
                    UPDATE [Planning].[PlannerEntries] SET CompletedThroughDate=@Date,
                        CompletedSnapshot=CASE WHEN @Type='R' THEN (SELECT Title,CONVERT(CHAR(5),CASE WHEN EXISTS(SELECT 1 FROM Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]=@Date AND OverrideTime=1)
                        THEN (SELECT [Time] FROM Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]=@Date) ELSE [Time] END,108) [Time],
                        CASE WHEN EXISTS(SELECT 1 FROM Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]=@Date AND OverrideTime=1) THEN CONVERT(BIT,1) ELSE SameTimeEveryDay END SameTimeEveryDay,
                            JSON_QUERY(COALESCE((SELECT Times FROM [Planning].[PlanTimings] WHERE Kind='E' AND Id=@Id),N'{}')) PlanTimes,
                            JSON_QUERY((SELECT Weekday,CONVERT(CHAR(5),[Start],108) Start,CONVERT(CHAR(5),[End],108) [End] FROM [Planning].[PlannerEntryTimes] WHERE EntryId=@Id FOR JSON PATH)) Times,
                            JSON_QUERY((SELECT Id,[Text],Position,CAST(1 AS BIT) AS IsChecked,COALESCE((SELECT p.CompletedAtUtc FROM [Planning].[PlannerEntryProgress] p WHERE p.EntryId=@Id AND p.[Date]=@Date AND p.ItemId=Id),SYSUTCDATETIME()) CompletedAtUtc FROM [Planning].[PlannerEntryItems] WHERE EntryId=@Id ORDER BY Position FOR JSON PATH)) AS Items
                            FROM [Planning].[PlannerEntries] WHERE Id=@Id FOR JSON PATH,WITHOUT_ARRAY_WRAPPER) END
                    WHERE Id=@Id;
                    DELETE FROM [Planning].[PlannerEntryProgress] WHERE EntryId=@Id AND [Date]<=@Date;
                END
                ELSE
                BEGIN
                    UPDATE [Planning].[PlannerEntries] SET CompletedAtUtc=SYSUTCDATETIME() WHERE Id=@Id;
                    UPDATE [Planning].[PlannerEntryItems] SET IsChecked=1,CompletedAtUtc=COALESCE(CompletedAtUtc,SYSUTCDATETIME()) WHERE EntryId=@Id;
                END;
            END;
        END
        ELSE IF @Action='Attend'
        BEGIN
            IF @Type<>'A' OR @Selected IS NULL OR @Date IS NULL OR @Date>@Today OR @Date<DATEADD(DAY,-5,@Today) OR [PlanningInternal].[EntryOccursOn](@Id,@Date)=0
                THROW 51600,'Attendance can be recorded for today and the previous five days only.',1;
            DELETE [Planning].[EntryOutcomes] WHERE EntryId=@Id AND [Date]=@Date;
            INSERT [Planning].[EntryOutcomes](EntryId,[Date],IsFulfilled) VALUES(@Id,@Date,@Selected);
        END
        ELSE IF @Action='Reuse'
        BEGIN
            IF @Type<>'R' OR @Scheduled=1 THROW 51600,'Only unassigned reusable lists can be restarted manually.',1;
            UPDATE [Planning].[PlannerEntries] SET CompletedAtUtc=NULL WHERE Id=@Id;
            UPDATE [Planning].[PlannerEntryItems] SET IsChecked=0,CompletedAtUtc=NULL WHERE EntryId=@Id;
        END
        ELSE IF @Action='RemoveSchedule'
        BEGIN
            IF @Type='P' BEGIN
                DELETE Planning.PermanentListDates WHERE EntryId=@Id AND [Date]>=@Today;
                UPDATE Planning.PlannerEntries SET ScheduleOptions=NULL,RuleFrom=NULL WHERE Id=@Id;
            END;
            UPDATE [Planning].[PlannerEntries] SET IsScheduled=0 WHERE Id=@Id;
            DELETE FROM [Planning].[PlannerEntryDates] WHERE EntryId=@Id AND [Date]>=@Today;
        END
        ELSE IF @Type='P' AND @Action IN ('HideOccurrence','Date')
        BEGIN
            IF @Date IS NULL OR @Date<@Today OR @Date>@Max OR @Selected IS NOT NULL
                THROW 51600,'Choose an editable list date.',1;
            DELETE Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]=@Date;
            IF @Action='HideOccurrence' BEGIN
                DELETE Planning.PermanentListDates WHERE EntryId=@Id AND [Date]=@Date;
                IF EXISTS(SELECT 1 FROM Planning.PlannerEntries WHERE Id=@Id AND RuleFrom<=@Date AND PlanningInternal.AssignmentMatches(ScheduleOptions,@Date)=1)
                    INSERT Planning.PlannerEntryDates(EntryId,[Date],IsIncluded) VALUES(@Id,@Date,0);
            END;
        END
        ELSE IF @Action='HideOccurrence'
        BEGIN
            -- Removing a calendar placement never changes locked checklist content.
            IF @Type='P' OR @Date IS NULL OR @Date<@Today OR @Date<=@Through OR @Date>@Max OR [PlanningInternal].[EntryOccursOn](@Id,@Date)=0
                THROW 51600,'Choose an existing scheduled occurrence.',1;
            IF @Recurring=1
            BEGIN
                UPDATE [Planning].[PlannerEntryDates] SET IsIncluded=0 WHERE EntryId=@Id AND [Date]=@Date;
                IF @@ROWCOUNT=0 INSERT [Planning].[PlannerEntryDates] ([EntryId],[Date],[IsIncluded]) VALUES(@Id,@Date,0);
            END
            ELSE UPDATE [Planning].[PlannerEntries] SET IsScheduled=0 WHERE Id=@Id;
        END
        ELSE IF @Action='Date'
        BEGIN
            IF @Type='P' OR @Date IS NULL OR @Date<@Today OR @Date>@Max OR (@Completed IS NOT NULL AND @Type IN ('S','O'))
                THROW 51600,'Choose an editable date within the next 24 months.',1;
            IF @Recurring=1
            BEGIN
                IF @Date<=@Through THROW 51602,'Completed occurrences are locked.',1;
                IF @Selected IS NOT NULL AND EXISTS(SELECT 1 FROM Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]=@Date)
                    UPDATE Planning.PlannerEntryDates SET IsIncluded=@Selected WHERE EntryId=@Id AND [Date]=@Date;
                ELSE IF @Selected IS NULL DELETE FROM Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]=@Date;
                ELSE INSERT [Planning].[PlannerEntryDates] ([EntryId],[Date],[IsIncluded]) VALUES(@Id,@Date,@Selected);
                IF @Selected=1 UPDATE [Planning].[PlannerEntries] SET IsScheduled=1 WHERE Id=@Id;
            END
            ELSE
            BEGIN
                IF @Selected IS NULL THROW 51600,'Choose whether to show this date.',1;
                UPDATE [Planning].[PlannerEntries] SET [Date]=@Date,IsScheduled=@Selected WHERE Id=@Id;
            END;
        END
        ELSE IF @Action='Delete'
        BEGIN
            IF @Type NOT IN ('A','T') THROW 51600,'Only appointments and tasks are removed through this control.',1;
            EXEC [PlanningInternal].[ArchivePlanSource]'E',@Id;
            DELETE FROM [Planning].[PlanTimings] WHERE Kind='E' AND Id=@Id;
            DELETE FROM [Planning].[PlanCompletions] WHERE Kind='E' AND Id=@Id;
            DELETE FROM [Planning].[PlannerEntries] WHERE Id=@Id;
        END
        ELSE THROW 51600,'Choose a supported action.',1;
        -- Record click order in the same transaction as the checklist update,
        -- including checks made outside Day Plan.
        IF @Action IN ('Check','Complete','Attend')
        BEGIN
            DECLARE @Origin DATE=COALESCE(@Date,@Fixed,@Today),@Path NVARCHAR(800)=CASE WHEN @Action='Check' THEN N'root/i'+LOWER(CONVERT(NVARCHAR(36),@ItemId)) ELSE N'root' END;
            IF @Selected=0 DELETE FROM [Planning].[PlanCompletions] WHERE Kind='E' AND Id=@Id AND Origin=@Origin AND Path=@Path;
            ELSE IF NOT EXISTS(SELECT 1 FROM [Planning].[PlanCompletions] WHERE Kind='E' AND Id=@Id AND Origin=@Origin AND Path=@Path)
                INSERT [Planning].[PlanCompletions](Kind,Id,Origin,Path) VALUES('E',@Id,@Origin,@Path);
            IF @Action='Complete' AND @Type IN ('O','R')
                INSERT [Planning].[PlanCompletions](Kind,Id,Origin,Path)
                SELECT 'E',@Id,@Origin,N'root/i'+LOWER(CONVERT(NVARCHAR(36),i.Id)) FROM [Planning].[PlannerEntryItems] i WHERE EntryId=@Id
                AND NOT EXISTS(SELECT 1 FROM [Planning].[PlanCompletions] p WHERE Kind='E' AND p.Id=@Id AND Origin=@Origin AND Path=N'root/i'+LOWER(CONVERT(NVARCHAR(36),i.Id)));
        END
        IF @Action IN('Check','Complete','Attend')
        BEGIN
            DECLARE @Recorded BIT=COALESCE(@Selected,1);
            EXEC [PlanningInternal].[RecordHistoricalProgress]'E',@Id,@Origin,@Path,@Recorded;
            IF @Action='Complete' AND @Type IN('O','R')
            BEGIN
                DECLARE @RecordedPath NVARCHAR(800);
                DECLARE recorded_items CURSOR LOCAL FAST_FORWARD FOR SELECT N'root/i'+LOWER(CONVERT(NVARCHAR(36),Id))FROM [Planning].[PlannerEntryItems]WHERE EntryId=@Id;
                OPEN recorded_items;FETCH NEXT FROM recorded_items INTO @RecordedPath;
                WHILE @@FETCH_STATUS=0 BEGIN EXEC [PlanningInternal].[RecordHistoricalProgress]'E',@Id,@Origin,@RecordedPath,1;FETCH NEXT FROM recorded_items INTO @RecordedPath;END;
                CLOSE recorded_items;DEALLOCATE recorded_items;
            END;
        END;
        UPDATE [Planning].[PlannerEntries] SET ModifiedOnUtc=SYSUTCDATETIME() WHERE Id=@Id;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
