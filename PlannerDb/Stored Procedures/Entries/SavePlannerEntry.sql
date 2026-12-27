-- PlannerDb/Stored Procedures/Entries/SavePlannerEntry.sql
-- Atomic definition create/update used by PlannerEntryRepository. Checks creation token and
-- entry/calendar versions before persisting type-specific JSON fields and ordered checklist
-- content; progress actions use ApplyPlannerEntryAction.

CREATE PROCEDURE [Planning].[SavePlannerEntry]
    @Id INT=NULL OUTPUT, @CreationToken UNIQUEIDENTIFIER=NULL,
    @ExpectedVersion BINARY(8)=NULL, @CalendarVersion BINARY(8), @Definition NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        IF @Id IS NULL
        BEGIN
            SELECT @Id=Id FROM [Planning].[PlannerEntries] WHERE CreationToken=@CreationToken;
            IF @Id IS NOT NULL BEGIN COMMIT TRANSACTION; RETURN; END;
            IF @CreationToken IS NULL THROW 51600,'A creation token is required.',1;
        END;
        IF @CalendarVersion IS NULL OR @CalendarVersion<>(SELECT Version FROM [Planning].[PlannerSettings] WHERE Id=1)
            THROW 51601,'Calendar settings changed. Reload before saving.',1;
        DECLARE @OldType CHAR(1),@OldDate DATE,@OldStart DATE,@OldScheduled BIT,@Version BINARY(8),@Completed DATETIME2(3);
        IF @Id IS NOT NULL
        BEGIN
            SELECT @OldType=[Type],@OldDate=[Date],@OldStart=IntervalStartDate,@OldScheduled=IsScheduled,@Version=Version,@Completed=CompletedAtUtc FROM [Planning].[PlannerEntries] WHERE Id=@Id;
            IF @Version IS NULL THROW 51603,'This entry no longer exists.',1;
            IF @ExpectedVersion IS NULL OR @ExpectedVersion<>@Version THROW 51601,'This entry changed. Reload before saving.',1;
            IF @OldType IN ('S','O') AND @Completed IS NOT NULL THROW 51602,'Completed to-dos are locked.',1;
        END;
        IF ISJSON(@Definition)<>1 THROW 51600,'Provide an entry definition.',1;
        DECLARE @Title NVARCHAR(150),@Type CHAR(1),@Date DATE,@Time TIME(0),@End TIME(0),@Recurring BIT,@Scheduled BIT,
            @Kind CHAR(1),@Mask TINYINT,@Mode CHAR(1),@Same BIT,@Location NVARCHAR(250),@Attendees NVARCHAR(1000),
            @AllDay BIT,@Every INT,@Unit CHAR(1),@Start DATE;
        SELECT @Title=LTRIM(RTRIM(Title)),@Type=[Type],@Date=[Date],@Time=[Time],@End=EndTime,@Recurring=IsRecurring,@Scheduled=IsScheduled,
            @Kind=DayKind,@Mask=WeekdayMask,@Mode=WeekdayMode,@Same=SameTimeEveryDay,@Location=Location,@Attendees=Attendees,
            @AllDay=COALESCE(IsAllDay,0),@Every=IntervalEvery,@Unit=IntervalUnit,@Start=IntervalStartDate
        FROM OPENJSON(@Definition) WITH (Title NVARCHAR(150) '$.title',[Type] CHAR(1) '$.type',[Date] DATE '$.date',[Time] TIME(0) '$.time',
            EndTime TIME(0) '$.endTime',IsRecurring BIT '$.isRecurring',IsScheduled BIT '$.isScheduled',DayKind CHAR(1) '$.dayKind',
            WeekdayMask TINYINT '$.weekdayMask',WeekdayMode CHAR(1) '$.weekdayMode',SameTimeEveryDay BIT '$.sameTimeEveryDay',Location NVARCHAR(250) '$.location',Attendees NVARCHAR(1000) '$.attendees',
            IsAllDay BIT '$.isAllDay',IntervalEvery INT '$.intervalEvery',IntervalUnit CHAR(1) '$.intervalUnit',IntervalStartDate DATE '$.intervalStartDate');
        DECLARE @Today DATE=CONVERT(DATE,SYSDATETIMEOFFSET() AT TIME ZONE 'GMT Standard Time'),@Max DATE;
        SET @Max=EOMONTH(DATEADD(MONTH,24,@Today));
        IF (@Every IS NOT NULL OR @Unit IS NOT NULL OR @Start IS NOT NULL) AND
            (@Every IS NULL OR @Every NOT BETWEEN 1 AND 999 OR @Unit IS NULL OR @Unit NOT IN ('D','W','M','Y') OR @Start IS NULL OR @Start>@Max
             OR (@Start<@Today AND (@OldStart IS NULL OR @Start<>@OldStart)) OR @Type NOT IN ('R','T','A') OR @Recurring<>1
             OR @Kind IS NOT NULL OR @Mask IS NOT NULL OR @Mode IS NOT NULL)
            THROW 51600,'Choose a valid interval and start date instead of weekday or category rules.',1;
        IF @AllDay=1 AND (@Type<>'A' OR @Time IS NOT NULL OR @End IS NOT NULL OR @Same<>1)
            THROW 51600,'All-day appointments do not have times.',1;
        IF @Type IS NULL OR @Type NOT IN ('S','O','R','P','T','A') OR (@OldType IS NOT NULL AND @OldType<>@Type)
            OR @Title IS NULL OR LEN(@Title)=0 OR LEN(JSON_VALUE(@Definition,'$.title'))>150
            OR LEN(JSON_VALUE(@Definition,'$.location'))>250 OR LEN(JSON_VALUE(@Definition,'$.attendees'))>1000
            OR @Recurring IS NULL OR @Scheduled IS NULL OR @Same IS NULL
            THROW 51600,'Choose a valid type and title.',1;
        IF (@Type IN ('S','O','P') AND @Recurring<>0) OR (@Type IN ('R','T') AND @Recurring<>1)
            OR (@Type='P' AND (@Scheduled<>0 OR @Date IS NOT NULL OR @Time IS NOT NULL OR @End IS NOT NULL))
            OR (@Recurring=1 AND @Date IS NOT NULL)
            OR (@Type IN ('S','O') AND @Date IS NULL)
            OR (@Type='A' AND @Recurring=0 AND @Date IS NULL)
            OR (@Date IS NOT NULL AND (@Date>@Max OR (@Date<@Today AND (@OldDate IS NULL OR @Date<>@OldDate))))
            OR (@Kind IS NOT NULL AND @Kind NOT IN ('W','H')) OR (@Mask IS NOT NULL AND @Mask NOT BETWEEN 1 AND 127)
            OR (@Kind IS NOT NULL AND @Mask IS NOT NULL AND (@Mode IS NULL OR @Mode NOT IN ('O','A')))
            OR ((@Kind IS NULL OR @Mask IS NULL) AND @Mode IS NOT NULL)
            OR (@Recurring=0 AND (@Kind IS NOT NULL OR @Mask IS NOT NULL OR @Mode IS NOT NULL))
            OR (@Scheduled=1 AND @Recurring=1 AND @Every IS NULL AND @Kind IS NULL AND @Mask IS NULL AND NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntryDates] WHERE EntryId=@Id AND IsIncluded=1))
            THROW 51600,'Choose valid dates and a recurrence rule.',1;
        IF (@Type<>'A' AND (@Location IS NOT NULL OR @Attendees IS NOT NULL OR @End IS NOT NULL))
            OR (@Same=0 AND (@Recurring=0 OR @Type NOT IN ('A','T','R')))
            OR (@Type='A' AND @AllDay=0 AND @Same=1 AND (@Time IS NULL OR @End IS NULL OR @Time=@End))
            THROW 51600,'Provide valid appointment times and details.',1;
        DECLARE @Items TABLE(Id UNIQUEIDENTIFIER,[Text] NVARCHAR(300),Position INT,IsChecked BIT,CompletedAtUtc DATETIME2(3));
        INSERT @Items SELECT j.Id,LTRIM(RTRIM(j.[Text])),CONVERT(INT,a.[key])+1,COALESCE(old.IsChecked,0),old.CompletedAtUtc
        FROM OPENJSON(@Definition,'$.items') a
        CROSS APPLY OPENJSON(a.value) WITH (Id UNIQUEIDENTIFIER '$.id',[Text] NVARCHAR(300) '$.text') j
        LEFT JOIN [Planning].[PlannerEntryItems] old ON old.EntryId=@Id AND old.Id=j.Id;
        IF (SELECT COUNT(*) FROM @Items)>200 OR (@Type IN ('S','T','A') AND EXISTS(SELECT 1 FROM @Items))
            OR EXISTS(SELECT 1 FROM @Items WHERE Id IS NULL OR Id='00000000-0000-0000-0000-000000000000' OR [Text] IS NULL OR LEN([Text])=0)
            OR EXISTS(SELECT Id FROM @Items GROUP BY Id HAVING COUNT(*)>1)
            OR EXISTS(SELECT 1 FROM OPENJSON(@Definition,'$.items') WHERE LEN(JSON_VALUE(value,'$.text'))>300)
            THROW 51600,'Use distinct item IDs and text up to 300 characters.',1;
        DECLARE @Times TABLE(Weekday INT,[Start] TIME(0),[End] TIME(0));
        IF @Type='O' AND @Id IS NOT NULL AND EXISTS(SELECT 1 FROM @Items) AND NOT EXISTS(SELECT 1 FROM @Items WHERE IsChecked=0)
            THROW 51600,'Complete the list using its confirmation before removing the last unfinished item.',1;
        INSERT @Times SELECT Weekday,[Start],[End] FROM OPENJSON(@Definition,'$.times') WITH (Weekday INT '$.weekday',[Start] TIME(0) '$.start',[End] TIME(0) '$.end');
        IF (@Same=1 AND EXISTS(SELECT 1 FROM @Times)) OR (@Same=0 AND @Type='A' AND (SELECT COUNT(*) FROM @Times)<>7)
            OR EXISTS(SELECT 1 FROM @Times WHERE Weekday IS NULL OR Weekday NOT BETWEEN 0 AND 6 OR [Start] IS NULL OR (@Type='A' AND ([End] IS NULL OR [End]=[Start])) OR (@Type IN ('T','R') AND [End] IS NOT NULL))
            OR EXISTS(SELECT Weekday FROM @Times GROUP BY Weekday HAVING COUNT(*)>1)
            THROW 51600,'Provide one valid time for each weekday.',1;
        -- Freeze the preceding dates and both clocks before replacing an appointment rule.
        -- Existing explicit inclusions/exclusions from the effective date onward stay in place.
        DECLARE @From DATE = JSON_VALUE(@Definition,'$.effectiveFrom');
        IF @From IS NOT NULL
        BEGIN
            IF @Id IS NULL OR @Type<>'A' OR @Recurring<>1 OR @Scheduled<>1 OR @From<@Today OR @From>@Max
                OR NOT EXISTS(SELECT 1 FROM Planning.PlannerEntries WHERE Id=@Id AND IsRecurring=1 AND IsScheduled=1)
                OR PlanningInternal.EntryOccursOn(@Id,@From)=0
                THROW 51600,'Choose a scheduled appointment on an editable date.',1;
            DECLARE @Earlier TABLE ([Date] DATE PRIMARY KEY,[Time] TIME(0),EndTime TIME(0));
            INSERT @Earlier
            SELECT d.[Date],
                CASE WHEN o.OverrideTime=1 THEN o.[Time] WHEN e.SameTimeEveryDay=1 THEN e.[Time] ELSE t.[Start] END,
                CASE WHEN o.OverrideTime=1 THEN o.EndTime WHEN e.SameTimeEveryDay=1 THEN e.EndTime ELSE t.[End] END
            FROM Planning.PlannerEntries e
            CROSS APPLY GENERATE_SERIES(0,DATEDIFF(DAY,@Today,@From)-1,1) n
            CROSS APPLY (SELECT DATEADD(DAY,n.value,@Today) [Date]) d
            LEFT JOIN Planning.PlannerEntryDates o ON o.EntryId=e.Id AND o.[Date]=d.[Date]
            LEFT JOIN Planning.PlannerEntryTimes t ON t.EntryId=e.Id AND t.Weekday=DATEDIFF(DAY,'19000101',d.[Date])%7
            WHERE e.Id=@Id AND PlanningInternal.EntryOccursOn(@Id,d.[Date])=1;
            DELETE Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]>=@Today AND [Date]<@From AND IsIncluded=1;
            INSERT Planning.PlannerEntryDates(EntryId,[Date],IsIncluded,OverrideTime,[Time],EndTime)
                SELECT @Id,[Date],1,1,[Time],EndTime FROM @Earlier;
        END;
        IF @Id IS NULL
        BEGIN
            INSERT [Planning].[PlannerEntries](CreationToken,[Type],Title,CreatedDate,[Date],[Time],EndTime,IsRecurring,IsScheduled,DayKind,WeekdayMask,WeekdayMode,SameTimeEveryDay,Location,Attendees,IsAllDay,IntervalEvery,IntervalUnit,IntervalStartDate)
            VALUES(@CreationToken,@Type,@Title,@Today,@Date,@Time,@End,@Recurring,@Scheduled,@Kind,@Mask,@Mode,@Same,@Location,@Attendees,@AllDay,@Every,@Unit,@Start);
            SET @Id=CONVERT(INT,SCOPE_IDENTITY());
        END
        ELSE
            UPDATE [Planning].[PlannerEntries] SET RuleFrom=COALESCE(@From,RuleFrom),Title=@Title,[Date]=@Date,[Time]=@Time,EndTime=@End,IsRecurring=@Recurring,IsScheduled=@Scheduled,
                DayKind=@Kind,WeekdayMask=@Mask,WeekdayMode=@Mode,SameTimeEveryDay=@Same,Location=@Location,Attendees=@Attendees,ModifiedOnUtc=SYSUTCDATETIME(),
                IsAllDay=@AllDay,IntervalEvery=@Every,IntervalUnit=@Unit,IntervalStartDate=@Start
            WHERE Id=@Id;
        -- Preserve checked items by identity across renames and reordering.
        DECLARE @Progress TABLE([Date] DATE,ItemId UNIQUEIDENTIFIER,CompletedAtUtc DATETIME2(3));
        INSERT @Progress SELECT [Date],ItemId,CompletedAtUtc FROM [Planning].[PlannerEntryProgress] WHERE EntryId=@Id AND ItemId IN (SELECT Id FROM @Items);
        DELETE FROM [Planning].[PlannerEntryItems] WHERE EntryId=@Id;
        INSERT [Planning].[PlannerEntryItems] ([EntryId],[Id],[Text],[Position],[IsChecked],[CompletedAtUtc]) SELECT @Id,Id,[Text],Position,IsChecked,CompletedAtUtc FROM @Items;
        INSERT [Planning].[PlannerEntryProgress] ([EntryId],[Date],[ItemId],[CompletedAtUtc]) SELECT @Id,[Date],ItemId,CompletedAtUtc FROM @Progress;
        DELETE FROM [Planning].[PlannerEntryTimes] WHERE EntryId=@Id;
        INSERT [Planning].[PlannerEntryTimes] ([EntryId],[Weekday],[Start],[End]) SELECT @Id,Weekday,[Start],[End] FROM @Times;
        DECLARE @InitialAssignment NVARCHAR(MAX)=JSON_QUERY(@Definition,'$.assignment');
        IF @InitialAssignment IS NOT NULL BEGIN
            IF @Type<>'A' OR @OldType IS NOT NULL THROW 51600,'Invalid initial schedule.',1;
            EXEC PlanningInternal.SaveAssignment 'E',@Id,@CalendarVersion,@InitialAssignment;
        END;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
