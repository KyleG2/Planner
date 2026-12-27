-- Called under the planning graph lock from a standalone Save or an atomic draft publication.
CREATE PROCEDURE PlanningInternal.SaveAssignment @Kind CHAR(1),@Id INT,@Calendar BINARY(8),@Schedule NVARCHAR(MAX)
AS
BEGIN
 SET NOCOUNT ON; SET XACT_ABORT ON;
 IF @@TRANCOUNT=0 OR @Calendar IS NULL OR NOT EXISTS(SELECT 1 FROM Planning.PlannerSettings WHERE Id=1 AND Version=@Calendar)
  THROW 51601,'Calendar settings changed. Review your schedule before saving.',1;
 IF ISJSON(@Schedule,OBJECT)<>1 THROW 51600,'Provide a schedule.',1;
 DECLARE @Today DATE=CONVERT(DATE,SYSDATETIMEOFFSET() AT TIME ZONE 'GMT Standard Time'),@From DATE=JSON_VALUE(@Schedule,'$.effectiveFrom'),
  @Only DATE=JSON_VALUE(@Schedule,'$.onlyOccurrence'),@Day CHAR(1)=JSON_VALUE(@Schedule,'$.dayKind'),@Mask INT=JSON_VALUE(@Schedule,'$.weekdayMask'),
  @Mode CHAR(1)=JSON_VALUE(@Schedule,'$.weekdayMode'),@Every INT=JSON_VALUE(@Schedule,'$.intervalEvery'),@Unit CHAR(1)=JSON_VALUE(@Schedule,'$.intervalUnit'),
  @Start DATE=JSON_VALUE(@Schedule,'$.intervalStartDate'),@Repeat BIT=IIF(JSON_VALUE(@Schedule,'$.repeat')='true',1,0),
  @Same BIT=IIF(JSON_VALUE(@Schedule,'$.sameTimeEveryDay')='false',0,1),@Time TIME(0)=JSON_VALUE(@Schedule,'$.time'),
  @Type CHAR(1),@Through DATE,@OldScheduled BIT,@Completed DATETIME2(3),@First DATE,@Fixed DATE,@OldSame BIT,@OldTime TIME(0),@OldFrom DATE,@Existing NVARCHAR(MAX);
 SET @From=COALESCE(@Only,@From,@Today);
 IF @From<@Today OR @From>EOMONTH(DATEADD(MONTH,24,@Today)) THROW 51600,'Choose a current or future effective date.',1;
 DECLARE @EndTime TIME(0)=JSON_VALUE(@Schedule,'$.endTime'),@AllDay BIT=IIF(JSON_VALUE(@Schedule,'$.isAllDay')='true',1,0);
 DECLARE @Rows TABLE([Date] DATE PRIMARY KEY,Included BIT,OverrideTime BIT,[Time] TIME(0),EndTime TIME(0));
 INSERT @Rows SELECT [Date],Included,COALESCE(OverrideTime,0),[Time],EndTime FROM OPENJSON(@Schedule,'$.dates')
  WITH ([Date] DATE '$.date',Included BIT '$.isIncluded',OverrideTime BIT '$.overrideTime',[Time] TIME(0) '$.time',EndTime TIME(0) '$.endTime');
 IF EXISTS(SELECT 1 FROM @Rows WHERE [Date]<@Today OR [Date]>EOMONTH(DATEADD(MONTH,24,@Today)) OR Included IS NULL)
  THROW 51600,'A selected date is outside the calendar.',1;
 EXEC PlanningInternal.ReadAssignment @Kind,@Id,@Existing OUTPUT;
 IF @Every IS NOT NULL AND @Start<@Today AND @Start<>COALESCE(TRY_CONVERT(DATE,JSON_VALUE(@Existing,'$.schedule.intervalStartDate')),'19000101')
  THROW 51600,'A new interval must start today or later.',1;
 IF @Kind='E' SELECT @Type=Type,@Through=CompletedThroughDate,@OldScheduled=IsScheduled,@Completed=CompletedAtUtc,@First=CreatedDate,@Fixed=[Date],@OldSame=SameTimeEveryDay,@OldTime=[Time],@OldFrom=RuleFrom FROM Planning.PlannerEntries WHERE Id=@Id;
 IF @Kind='E' AND @Type IS NULL
  THROW 51602,'This item cannot be rescheduled.',1;
 IF @OldScheduled=1 AND @Through>=@From THROW 51602,'Completed occurrences retain their schedule. Choose a later effective date.',1;
 DECLARE @MoveTo DATE=JSON_VALUE(@Schedule,'$.moveTo');
 IF @MoveTo IS NOT NULL AND (ISNULL(@Type,'')<>'A' OR @Only IS NULL OR @MoveTo<@Today OR @MoveTo>EOMONTH(DATEADD(MONTH,24,@Today)))
  THROW 51600,'Choose one appointment and a valid destination.',1;
 IF @Type='A' AND (
   (@AllDay=0 AND @Same=1 AND (@Time IS NULL OR @EndTime IS NULL OR @Time=@EndTime))
   OR (@AllDay=1 AND (@Time IS NOT NULL OR @EndTime IS NOT NULL OR @Same=0))
   OR (@Same=0 AND (SELECT COUNT(*) FROM OPENJSON(@Schedule,'$.times') WITH([start] TIME(0),[end] TIME(0)) WHERE [start]<>[end])<>7)
   OR EXISTS(SELECT 1 FROM @Rows WHERE Included=1 AND OverrideTime=1 AND
      ([Time] IS NULL OR EndTime IS NULL OR [Time]=EndTime)))
   THROW 51600,'Choose distinct appointment start and end times or select All day.',1;
 IF @Only IS NOT NULL BEGIN
  IF @Kind='R' BEGIN
   IF (SELECT COUNT(*) FROM @Rows)<>1 OR NOT EXISTS(SELECT 1 FROM @Rows WHERE [Date]=@Only)
    OR COALESCE((SELECT CONVERT(INT,IsIncluded) FROM Planning.RoutineDateOverrides WHERE RoutineId=@Id AND [Date]=@Only),
       CASE WHEN EXISTS(SELECT 1 FROM Planning.Routines WHERE Id=@Id AND RuleFrom>@Only) THEN 0
            ELSE PlanningInternal.AssignmentMatches(JSON_QUERY(@Existing,'$.schedule'),@Only) END,0)=0
    THROW 51600,'Choose an existing routine occurrence.',1;
   DELETE Planning.RoutineDateOverrides WHERE RoutineId=@Id AND [Date]=@Only;
   INSERT Planning.RoutineDateOverrides(RoutineId,[Date],IsIncluded,OverrideTime,[Time])
    SELECT @Id,[Date],Included,OverrideTime,[Time] FROM @Rows;
   -- Change only this date's container offsets. Keep the rule and other overrides intact.
   DECLARE @Shifts NVARCHAR(MAX)=(
    SELECT [key],minutes,[from],single FROM (
     SELECT [key],minutes,[from],single FROM OPENJSON(@Existing,'$.schedule.containerShifts')
       WITH ([key] NVARCHAR(80), minutes INT, [from] DATE, single BIT) WHERE single=0 OR [from]<>@Only
     UNION ALL
     SELECT [key],minutes,[from],single FROM OPENJSON(@Schedule,'$.containerShifts')
       WITH ([key] NVARCHAR(80), minutes INT, [from] DATE, single BIT) WHERE single=1 AND [from]=@Only
    ) offsetsForDate FOR JSON PATH);
   UPDATE Planning.Routines SET ModifiedOn=SYSUTCDATETIME(),
    ScheduleOptions=JSON_MODIFY(COALESCE(ScheduleOptions,JSON_MODIFY(JSON_QUERY(@Existing,'$.schedule'),'$.dates',NULL)),
      '$.containerShifts',JSON_QUERY(@Shifts)) WHERE Id=@Id;
   UPDATE Planning.PlannerSettings SET WorkWeekMask=WorkWeekMask WHERE Id=1;
   RETURN;
  END;
  IF @Kind='E' AND @Type='P' BEGIN
   IF (SELECT COUNT(*) FROM @Rows)<>1 OR NOT EXISTS(SELECT 1 FROM @Rows WHERE [Date]=@Only)
    OR NOT EXISTS(SELECT 1 FROM Planning.PermanentListDates WHERE EntryId=@Id AND [Date]=@Only) AND
       (NOT EXISTS(SELECT 1 FROM Planning.PlannerEntries WHERE Id=@Id AND RuleFrom<=@Only AND PlanningInternal.AssignmentMatches(ScheduleOptions,@Only)=1)
        OR EXISTS(SELECT 1 FROM Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]=@Only AND IsIncluded=0))
    THROW 51600,'Choose an existing permanent-list date.',1;
   DELETE Planning.PermanentListDates WHERE EntryId=@Id AND [Date]=@Only;
   DELETE Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]=@Only;
   INSERT Planning.PermanentListDates(EntryId,[Date],OverrideTime,[Time]) SELECT @Id,[Date],1,[Time] FROM @Rows WHERE Included=1;
   INSERT Planning.PlannerEntryDates(EntryId,[Date],IsIncluded) SELECT @Id,[Date],0 FROM @Rows WHERE Included=0;
   UPDATE Planning.PlannerEntries SET ModifiedOnUtc=SYSUTCDATETIME() WHERE Id=@Id;
   RETURN;
  END;
  IF @Type='A' BEGIN
   IF (SELECT COUNT(*) FROM @Rows)<>1 OR NOT EXISTS(SELECT 1 FROM @Rows WHERE [Date]=@Only)
    OR NOT EXISTS(SELECT 1 FROM Planning.PlannerEntries WHERE Id=@Id AND IsRecurring=1)
    OR PlanningInternal.EntryOccursOn(@Id,@Only)<>1 OR EXISTS(SELECT 1 FROM Planning.EntryOutcomes WHERE EntryId=@Id AND [Date]=@Only)
    THROW 51602,'Choose an existing appointment without recorded attendance.',1;
   IF @MoveTo<>@Only BEGIN
    IF PlanningInternal.EntryOccursOn(@Id,@MoveTo)=1 OR EXISTS(SELECT 1 FROM Planning.EntryOutcomes WHERE EntryId=@Id AND [Date]=@MoveTo)
     THROW 51600,'This appointment already appears on the destination date.',1;
    DELETE Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date] IN (@Only,@MoveTo);
    INSERT Planning.PlannerEntryDates(EntryId,[Date],IsIncluded) VALUES(@Id,@Only,0);
   END
   ELSE DELETE Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]=@Only;
   INSERT Planning.PlannerEntryDates(EntryId,[Date],IsIncluded,OverrideTime,[Time],EndTime)
    SELECT @Id,COALESCE(@MoveTo,[Date]),Included,OverrideTime,[Time],EndTime FROM @Rows;
   UPDATE Planning.PlannerEntries SET ModifiedOnUtc=SYSUTCDATETIME() WHERE Id=@Id;
   RETURN;
  END;
  IF @Kind<>'E' OR @Type NOT IN ('T','R') OR PlanningInternal.EntryOccursOn(@Id,@Only)=0 OR (SELECT COUNT(*) FROM @Rows)<>1 OR NOT EXISTS(SELECT 1 FROM @Rows WHERE [Date]=@Only)
   THROW 51600,'Choose one scheduled occurrence of a repeating to-do.',1;
  DELETE Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]=@Only;
  INSERT Planning.PlannerEntryDates(EntryId,[Date],IsIncluded,OverrideTime,[Time]) SELECT @Id,[Date],Included,1,[Time] FROM @Rows;
  UPDATE Planning.PlannerEntries SET ModifiedOnUtc=SYSUTCDATETIME() WHERE Id=@Id; RETURN;
 END;
 DELETE @Rows WHERE [Date]<@From;
 DECLARE @RuleStart DATE=GREATEST(@From,TRY_CONVERT(DATE,JSON_VALUE(@Schedule,'$.ruleStart')));
 IF @RuleStart>EOMONTH(DATEADD(MONTH,24,@Today)) THROW 51600,'Choose a start within the calendar.',1;
 -- Compute change points once against the versioned calendar, never pin future dates.
 SET @Schedule=JSON_MODIFY(@Schedule,'$.clockSteps',NULL);
 IF JSON_QUERY(@Schedule,'$.progression') IS NOT NULL BEGIN
  DECLARE @Delta INT=JSON_VALUE(@Schedule,'$.progression.minutes'),@Frequency INT=JSON_VALUE(@Schedule,'$.progression.every'),
   @Limit TIME(0)=JSON_VALUE(@Schedule,'$.progression.limit'),@Points NVARCHAR(MAX);
  DECLARE @Distance INT=ABS(DATEDIFF(MINUTE,@Time,@Limit));
  IF @Repeat=0 OR @Time IS NULL OR @Limit IS NULL OR @Frequency NOT BETWEEN 1 AND 999 OR @Delta=0 OR SIGN(@Delta)<>SIGN(DATEDIFF(MINUTE,@Time,@Limit))
    THROW 51600,'Check the gradual start time and limit.',1;
  -- Editing manual dates must not restart a progression already in flight.
  IF JSON_QUERY(@Existing,'$.schedule.clockSteps') IS NOT NULL
    AND @RuleStart=GREATEST(@From,TRY_CONVERT(DATE,JSON_VALUE(@Existing,'$.schedule.ruleStart'))) AND NOT EXISTS(
    SELECT @Time,@Every,@Start,@Unit,@Day,@Mask,@Mode,@Delta,@Frequency,@Limit
    EXCEPT SELECT [time],intervalEvery,intervalStartDate,intervalUnit,dayKind,weekdayMask,weekdayMode,minutes,[every],lim
    FROM OPENJSON(@Existing,'$.schedule') WITH([time] TIME(0),intervalEvery INT,intervalStartDate DATE,intervalUnit CHAR(1),
     dayKind CHAR(1),weekdayMask INT,weekdayMode CHAR(1),minutes INT '$.progression.minutes',[every] INT '$.progression.every',lim TIME(0) '$.progression.limit'))
    SET @Points=JSON_QUERY(@Existing,'$.schedule.clockSteps');
  ELSE BEGIN
  ;WITH matches AS (
   SELECT d.[Date],ROW_NUMBER() OVER(ORDER BY d.[Date])-1 ordinal
   FROM GENERATE_SERIES(0,DATEDIFF(DAY,@From,EOMONTH(DATEADD(MONTH,24,@Today)))) n
   CROSS APPLY(SELECT DATEADD(DAY,n.value,@From) [Date]) d
   WHERE d.[Date]>=@RuleStart AND PlanningInternal.AssignmentMatches(@Schedule,d.[Date])=1)
  SELECT @Points=(SELECT [Date] [from],CONVERT(CHAR(5),DATEADD(MINUTE,SIGN(@Delta)*LEAST(@Distance,ABS(@Delta)*(ordinal/@Frequency)),@Time),108) [time]
   FROM matches WHERE ordinal>0 AND ordinal%@Frequency=0 AND ABS(@Delta)*(ordinal/@Frequency-1)<@Distance ORDER BY ordinal FOR JSON PATH);
  END;
  IF NOT EXISTS(SELECT 1 FROM OPENJSON(@Points) WITH ([time] TIME(0)) WHERE [time]=@Limit)
   THROW 51600,'Choose a smaller change period or a closer limit so the target is reached within the planning calendar.',1;
  SET @Schedule=JSON_MODIFY(@Schedule,'$.clockSteps',JSON_QUERY(@Points));
 END;
 DECLARE @Clocks NVARCHAR(MAX)=JSON_MODIFY(JSON_MODIFY(@Schedule,'$.dates',NULL),'$.onlyOccurrence',NULL);
 IF @Kind='R' BEGIN
  -- Retain preceding origins of overnight routines when the rule is changed today.
  DECLARE @PreviousRule NVARCHAR(MAX)=JSON_QUERY(@Existing,'$.schedule'),@Origin DATE=DATEADD(DAY,-30,@Today);
  SELECT @OldFrom=RuleFrom FROM Planning.Routines WHERE Id=@Id;
  WHILE @Origin<@From BEGIN
   IF (@OldFrom IS NULL OR @Origin>=@OldFrom) AND PlanningInternal.AssignmentMatches(@PreviousRule,@Origin)=1
    AND NOT EXISTS(SELECT 1 FROM Planning.RoutineDateOverrides WHERE RoutineId=@Id AND [Date]=@Origin)
    INSERT Planning.RoutineDateOverrides(RoutineId,[Date],IsIncluded,OverrideTime,[Time]) VALUES(@Id,@Origin,1,1,
     CASE WHEN JSON_VALUE(@PreviousRule,'$.sameTimeEveryDay')='false' THEN (SELECT [start] FROM OPENJSON(@PreviousRule,'$.times') WITH(weekday INT,[start] TIME(0)) WHERE weekday=(DATEDIFF(DAY,'19000101',@Origin)%7+7)%7) ELSE PlanningInternal.AssignmentClock(@PreviousRule,@Origin,TRY_CONVERT(TIME(0),JSON_VALUE(@PreviousRule,'$.time'))) END);
   SET @Origin=DATEADD(DAY,1,@Origin);
  END;
  DELETE Planning.RoutineSchedules WHERE RoutineId=@Id;
  IF @Repeat=1 INSERT Planning.RoutineSchedules(RoutineId,DayKind,WeekdayMask,WeekdayMode,IntervalEvery,IntervalUnit,IntervalStartDate) VALUES(@Id,@Day,@Mask,@Mode,@Every,@Unit,@Start);
  DELETE Planning.RoutineDateOverrides WHERE RoutineId=@Id AND [Date]>=@From;
  INSERT Planning.RoutineDateOverrides(RoutineId,[Date],IsIncluded,OverrideTime,[Time]) SELECT @Id,[Date],Included,OverrideTime,[Time] FROM @Rows;
  UPDATE Planning.Routines SET ScheduleOptions=@Clocks,RuleFrom=@RuleStart,ModifiedOn=SYSUTCDATETIME() WHERE Id=@Id;
  UPDATE Planning.PlannerSettings SET WorkWeekMask=WorkWeekMask WHERE Id=1;
 END
 ELSE IF @Type='P' BEGIN
  -- Pin earlier links and their original clocks before changing a permanent list's default.
  DECLARE @OldOptions NVARCHAR(MAX)=(SELECT ScheduleOptions FROM Planning.PlannerEntries WHERE Id=@Id);
  INSERT Planning.PermanentListDates(EntryId,[Date],OverrideTime)
   SELECT @Id,d.[Date],0 FROM GENERATE_SERIES(0,DATEDIFF(DAY,@Today,@From)-1,1) n
   CROSS APPLY (SELECT DATEADD(DAY,n.value,@Today) [Date]) d
   WHERE d.[Date]>=@OldFrom AND JSON_VALUE(@OldOptions,'$.repeat')='true' AND PlanningInternal.AssignmentMatches(@OldOptions,d.[Date])=1
    AND NOT EXISTS(SELECT 1 FROM Planning.PermanentListDates WHERE EntryId=@Id AND [Date]=d.[Date])
    AND NOT EXISTS(SELECT 1 FROM Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]=d.[Date] AND IsIncluded=0);
  UPDATE p SET OverrideTime=1,[Time]=CASE WHEN JSON_VALUE(@OldOptions,'$.sameTimeEveryDay')='false' THEN
    (SELECT [start] FROM OPENJSON(@OldOptions,'$.times') WITH(weekday INT,[start] TIME(0)) WHERE weekday=DATEDIFF(DAY,'19000101',p.[Date])%7)
    ELSE PlanningInternal.AssignmentClock(@OldOptions,p.[Date],TRY_CONVERT(TIME(0),JSON_VALUE(@OldOptions,'$.time'))) END
   FROM Planning.PermanentListDates p WHERE EntryId=@Id AND [Date]>=@Today AND [Date]<@From AND OverrideTime=0;
  DELETE Planning.PermanentListDates WHERE EntryId=@Id AND [Date]>=@From;
  DELETE Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]>=@From;
  INSERT Planning.PlannerEntryDates(EntryId,[Date],IsIncluded) SELECT @Id,[Date],0 FROM @Rows WHERE Included=0;
  INSERT Planning.PermanentListDates(EntryId,[Date],[Time],OverrideTime) SELECT @Id,[Date],[Time],OverrideTime FROM @Rows WHERE Included=1;
  UPDATE Planning.PlannerEntries SET ScheduleOptions=@Clocks,RuleFrom=@RuleStart,ModifiedOnUtc=SYSUTCDATETIME() WHERE Id=@Id;
 END
 ELSE BEGIN
  DECLARE @Count INT=(SELECT COUNT(*) FROM @Rows WHERE Included=1),@Target CHAR(1)=@Type,@FixedTime TIME(0),
   @One DATE=(SELECT MIN([Date]) FROM @Rows WHERE Included=1),@RepeatStart DATE,@NewDate DATE,
   @Restart BIT=0,@KeepFinished BIT=0,@Snapshot NVARCHAR(MAX);
  IF @Repeat=1 AND @Completed IS NOT NULL AND @OldScheduled=1 AND @Type IN ('S','O')
   SELECT TOP(1) @RepeatStart=d.[Date]
   FROM GENERATE_SERIES(0,DATEDIFF(DAY,@From,EOMONTH(DATEADD(MONTH,24,@Today)))) n
   CROSS APPLY (SELECT DATEADD(DAY,n.value,@From) [Date]) d
   WHERE NOT EXISTS(SELECT 1 FROM @Rows WHERE [Date]=d.[Date] AND Included=0)
     AND d.[Date]>=@RuleStart AND PlanningInternal.AssignmentMatches(@Schedule,d.[Date])=1 ORDER BY n.value;
  SET @NewDate=CASE WHEN @One<@RepeatStart THEN @One ELSE COALESCE(@RepeatStart,@One) END;
  IF @Type IN ('S','O') AND @Completed IS NOT NULL AND @NewDate IS NULL
   THROW 51600,'Choose a date for the new use of this completed to-do.',1;
  -- A new assignment from the library starts fresh. Date-scoped checks on existing recurring
  -- occurrences and ongoing permanent-list checks are independent of this restart.
  IF (@Repeat=1 OR @Count>0) AND
     (@OldScheduled=0 OR @Type IN ('S','O') AND (@Completed IS NOT NULL OR NOT EXISTS(SELECT 1 FROM @Rows WHERE [Date]=@Fixed AND Included=1)))
   SET @Restart=1;
  IF @Restart=1 AND @OldScheduled=1 AND @Completed IS NOT NULL AND @Type IN ('S','O') AND @Fixed<@NewDate
   SET @KeepFinished=1;

  IF @Repeat=1 OR @Count>1 OR @Fixed<@From AND @Count>0 AND @OldScheduled=1 OR @KeepFinished=1
   SET @Target=CASE @Type WHEN 'S' THEN 'T' WHEN 'O' THEN 'R' ELSE @Type END;

  IF @KeepFinished=1 AND @Type='O'
   SET @Snapshot=(SELECT Title,CONVERT(CHAR(5),[Time],108) [Time],SameTimeEveryDay,
     JSON_QUERY(COALESCE((SELECT Times FROM Planning.PlanTimings WHERE Kind='E' AND Id=@Id),N'{}')) PlanTimes,
     JSON_QUERY((SELECT Id,[Text],Position,IsChecked,CompletedAtUtc FROM Planning.PlannerEntryItems WHERE EntryId=@Id ORDER BY Position FOR JSON PATH)) Items
     FROM Planning.PlannerEntries WHERE Id=@Id FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);
  DECLARE @Multi BIT=IIF(@Target IN ('T','R') OR @Type='A' AND (@Repeat=1 OR @Count>1 OR @Fixed<@From AND @OldScheduled=1
   OR EXISTS(SELECT 1 FROM Planning.PlannerEntries WHERE Id=@Id AND IsRecurring=1)),1,0);
  DECLARE @OldEnd TIME(0)=(SELECT EndTime FROM Planning.PlannerEntries WHERE Id=@Id),@FixedEnd TIME(0);
  IF @Type='A' AND EXISTS(SELECT 1 FROM Planning.EntryOutcomes WHERE EntryId=@Id AND [Date]>=@From)
    THROW 51602,'Recorded attendance is protected. Choose a later start date.',1;
  IF @Multi=1 BEGIN
   -- Freeze membership and clocks before the effective boundary. A cutoff prevents the new rule from matching previously empty dates.
   DECLARE @Date DATE=COALESCE(@OldFrom,@First);
   WHILE @Date<@From BEGIN
    IF PlanningInternal.EntryOccursOn(@Id,@Date)=1 BEGIN
     SET @FixedTime=CASE WHEN @OldSame=1 THEN PlanningInternal.AssignmentClock(JSON_QUERY(@Existing,'$.schedule'),@Date,@OldTime) ELSE (SELECT [Start] FROM Planning.PlannerEntryTimes WHERE EntryId=@Id AND Weekday=DATEDIFF(DAY,'19000101',@Date)%7) END;
     SET @FixedEnd=CASE WHEN @OldSame=1 THEN DATEADD(MINUTE,COALESCE(DATEDIFF(MINUTE,@OldTime,@FixedTime),0),@OldEnd)
        ELSE (SELECT [End] FROM Planning.PlannerEntryTimes WHERE EntryId=@Id AND Weekday=DATEDIFF(DAY,'19000101',@Date)%7) END;
     IF NOT EXISTS(SELECT 1 FROM Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]=@Date)
      INSERT Planning.PlannerEntryDates(EntryId,[Date],IsIncluded,OverrideTime,[Time],EndTime) VALUES(@Id,@Date,1,1,@FixedTime,@FixedEnd);
     ELSE UPDATE Planning.PlannerEntryDates SET OverrideTime=1,[Time]=@FixedTime,EndTime=@FixedEnd WHERE EntryId=@Id AND [Date]=@Date AND OverrideTime=0;
    END;
    SET @Date=DATEADD(DAY,1,@Date);
   END;
  END;
  IF @Type='O' AND @Target='R' AND @Fixed IS NOT NULL AND @OldScheduled=1 AND @Completed IS NULL
     AND (@Fixed<@From OR @Restart=0)
   INSERT Planning.PlannerEntryProgress(EntryId,[Date],ItemId,CompletedAtUtc)
    SELECT @Id,@Fixed,Id,CompletedAtUtc FROM Planning.PlannerEntryItems WHERE EntryId=@Id AND IsChecked=1;
  IF @Restart=1 OR @Type='O' AND @Target='R'
   UPDATE Planning.PlannerEntryItems SET IsChecked=0,CompletedAtUtc=NULL WHERE EntryId=@Id AND IsChecked=1;
  IF @Restart=1
  BEGIN
   -- Completion overlays on the new or replaced dates must not turn the new work into completed
   -- work. Previously captured days and active dated checks on other occurrences are retained.
   DELETE c FROM Planning.PlanCompletions c WHERE c.Kind='E' AND c.Id=@Id AND c.Origin>=@From
    AND (@OldScheduled=0 OR @KeepFinished=0 OR c.Origin<>@Fixed);
   DELETE p FROM Planning.PlanHistoryProgress p WHERE p.Kind='E' AND p.Id=@Id AND p.Origin>=@From
    AND (@OldScheduled=0 OR @KeepFinished=0 OR p.Origin<>@Fixed);
  END;
  DELETE Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]>=@From;
  IF @Multi=1 INSERT Planning.PlannerEntryDates(EntryId,[Date],IsIncluded,OverrideTime,[Time],EndTime) SELECT @Id,[Date],Included,OverrideTime,[Time],EndTime FROM @Rows;
  IF @KeepFinished=1
  BEGIN
   IF NOT EXISTS(SELECT 1 FROM Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]=@Fixed)
    INSERT Planning.PlannerEntryDates(EntryId,[Date],IsIncluded,OverrideTime,[Time]) VALUES(@Id,@Fixed,1,1,@OldTime);
   IF NOT EXISTS(SELECT 1 FROM Planning.EntryOutcomes WHERE EntryId=@Id AND [Date]=@Fixed)
    INSERT Planning.EntryOutcomes(EntryId,[Date],IsFulfilled) VALUES(@Id,@Fixed,1);
  END;
  IF @Multi=0 SELECT @EndTime=CASE WHEN OverrideTime=1 THEN EndTime WHEN @Same=1 THEN @EndTime ELSE
   (SELECT [end] FROM OPENJSON(@Clocks,'$.times') WITH(weekday INT,[end] TIME(0)) WHERE weekday=DATEDIFF(DAY,'19000101',@One)%7) END,
   @Time=CASE WHEN OverrideTime=1 THEN [Time] WHEN @Same=1 THEN @Time ELSE
   (SELECT [start] FROM OPENJSON(@Clocks,'$.times') WITH(weekday INT,[start] TIME(0)) WHERE weekday=DATEDIFF(DAY,'19000101',@One)%7) END
   FROM @Rows WHERE [Date]=@One;
  UPDATE Planning.PlannerEntries SET ScheduleOptions=CASE WHEN JSON_QUERY(@Clocks,'$.progression') IS NOT NULL THEN @Clocks END,[Type]=@Target,IsScheduled=IIF(@Repeat=1 OR @Count>0 OR (@Multi=1 AND EXISTS(SELECT 1 FROM Planning.PlannerEntryDates WHERE EntryId=@Id AND IsIncluded=1)),1,0),
   IsRecurring=@Multi,IsAllDay=@AllDay,EndTime=@EndTime,[Date]=CASE WHEN @Multi=0 THEN COALESCE(@One,@Fixed,@Today) END,
   [Time]=@Time,SameTimeEveryDay=IIF(@Multi=0,1,@Same),DayKind=@Day,WeekdayMask=@Mask,WeekdayMode=@Mode,
   IntervalEvery=@Every,IntervalUnit=@Unit,IntervalStartDate=@Start,RuleFrom=@RuleStart,
   CompletedAtUtc=CASE WHEN @Restart=1 THEN NULL ELSE CompletedAtUtc END,
   CompletedThroughDate=CASE WHEN @KeepFinished=1 THEN @Fixed WHEN @Restart=1 AND @OldScheduled=0 AND CompletedThroughDate>=@From THEN NULL ELSE CompletedThroughDate END,
   CompletedSnapshot=CASE WHEN @KeepFinished=1 THEN @Snapshot WHEN @Restart=1 AND @OldScheduled=0 AND CompletedThroughDate>=@From THEN NULL ELSE CompletedSnapshot END,
   ModifiedOnUtc=SYSUTCDATETIME() WHERE Id=@Id;
  DELETE Planning.PlannerEntryTimes WHERE EntryId=@Id;
  IF @Same=0 AND @Multi=1 INSERT Planning.PlannerEntryTimes(EntryId,Weekday,[Start],[End]) SELECT @Id,weekday,[start],[end] FROM OPENJSON(@Schedule,'$.times') WITH(weekday INT,[start] TIME(0),[end] TIME(0)) WHERE [start] IS NOT NULL;
 END;
END;
