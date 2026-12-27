-- Read one editable assignment, retaining native overrides and the legacy root clock.
CREATE PROCEDURE PlanningInternal.ReadAssignment @Kind CHAR(1), @Id INT, @Result NVARCHAR(MAX) OUTPUT
AS
BEGIN
 SET NOCOUNT ON;
 DECLARE @Today DATE=CONVERT(DATE,SYSDATETIMEOFFSET() AT TIME ZONE 'GMT Standard Time'),
  @Options NVARCHAR(MAX),@Dates NVARCHAR(MAX),@Times NVARCHAR(MAX),@Version BINARY(8),@Type VARCHAR(10),
  @Day CHAR(1),@Mask INT,@Mode CHAR(1),@Every INT,@Unit CHAR(1),@Start DATE,@Time TIME(0),@Same BIT=1,@Fixed DATE,@Scheduled BIT,
  @RuleStart DATE,@Recurring BIT,@AllDay BIT,@EndTime TIME(0),@Title NVARCHAR(150),@Through DATE,@Completed DATETIME2(3);
 IF @Kind='R'
 BEGIN
  SELECT @Version=r.Version,@RuleStart=r.RuleFrom,@Title=r.Name,@Type=t.Code,@Options=r.ScheduleOptions,@Day=s.DayKind,@Mask=s.WeekdayMask,@Mode=s.WeekdayMode,
   @Every=s.IntervalEvery,@Unit=s.IntervalUnit,@Start=s.IntervalStartDate
   FROM Planning.Routines r JOIN Planning.RoutineTypes t ON t.Id=r.TypeId LEFT JOIN Planning.RoutineSchedules s ON s.RoutineId=r.Id WHERE r.Id=@Id;
  IF @Options IS NULL SELECT @Time=CONVERT(TIME(0),DATEADD(MINUTE,TRY_CONVERT(INT,JSON_VALUE(Times,'$.root'))%1440,CONVERT(DATETIME,'19000101'))) FROM Planning.PlanTimings WHERE Kind='R' AND Id=@Id;
  SELECT @Dates=(SELECT [Date] [date],IsIncluded isIncluded,CONVERT(CHAR(5),[Time],108) [time],OverrideTime overrideTime
    FROM Planning.RoutineDateOverrides WHERE RoutineId=@Id AND [Date]>=@Today ORDER BY [Date] FOR JSON PATH);
 END
 ELSE
 BEGIN
  SELECT @Version=Version,@Title=Title,@Type=[Type],@Fixed=[Date],@Scheduled=IsScheduled,@Day=DayKind,@Mask=WeekdayMask,@Mode=WeekdayMode,
   @Every=IntervalEvery,@Unit=IntervalUnit,@Start=IntervalStartDate,@Time=[Time],@Same=SameTimeEveryDay,@Through=CompletedThroughDate,@Completed=CompletedAtUtc,
   @RuleStart=RuleFrom,@Recurring=IsRecurring,@AllDay=IsAllDay,@EndTime=EndTime,@Options=ScheduleOptions FROM Planning.PlannerEntries WHERE Id=@Id;
  IF @Type='P'
   SELECT @Dates=(SELECT [date],isIncluded,[time],overrideTime FROM (
    SELECT [Date] [date],CAST(1 AS BIT) isIncluded,CONVERT(CHAR(5),[Time],108) [time],OverrideTime overrideTime FROM Planning.PermanentListDates WHERE EntryId=@Id
    UNION ALL SELECT [Date],IsIncluded,NULL,CAST(0 AS BIT) FROM Planning.PlannerEntryDates WHERE EntryId=@Id AND IsIncluded=0) q WHERE [date]>=@Today ORDER BY [date] FOR JSON PATH);
  ELSE BEGIN
   SELECT @Dates=(SELECT [date],isIncluded,[time],endTime,overrideTime FROM (
    SELECT [Date] [date],IsIncluded isIncluded,CONVERT(CHAR(5),[Time],108) [time],CONVERT(CHAR(5),EndTime,108) endTime,OverrideTime overrideTime FROM Planning.PlannerEntryDates WHERE EntryId=@Id
    UNION ALL SELECT @Fixed,CAST(1 AS BIT),NULL,NULL,CAST(0 AS BIT) WHERE @Scheduled=1 AND @Completed IS NULL AND @Fixed IS NOT NULL AND NOT EXISTS(SELECT 1 FROM Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]=@Fixed)) x
    WHERE [date]>=@Today ORDER BY [date] FOR JSON PATH);
   SELECT @Times=(SELECT Weekday weekday,CONVERT(CHAR(5),[Start],108) start,CONVERT(CHAR(5),[End],108) [end] FROM Planning.PlannerEntryTimes WHERE EntryId=@Id ORDER BY Weekday FOR JSON PATH);
   IF @Scheduled=0 SELECT @Day=NULL,@Mask=NULL,@Every=NULL,@Mode=NULL,@Unit=NULL,@Start=NULL;
  END;
 END;
 IF @Type='P' SELECT @Day=JSON_VALUE(@Options,'$.dayKind'),@Mask=JSON_VALUE(@Options,'$.weekdayMask'),@Mode=JSON_VALUE(@Options,'$.weekdayMode'),
  @Every=JSON_VALUE(@Options,'$.intervalEvery'),@Unit=JSON_VALUE(@Options,'$.intervalUnit'),@Start=JSON_VALUE(@Options,'$.intervalStartDate');
 IF @Options IS NOT NULL AND (@Type='P' OR @Kind='R') SELECT @Time=TRY_CONVERT(TIME(0),JSON_VALUE(@Options,'$.time')),@Same=CASE JSON_VALUE(@Options,'$.sameTimeEveryDay') WHEN 'false' THEN 0 ELSE 1 END,@Times=JSON_QUERY(@Options,'$.times');
 SET @Result=(SELECT @Version version,(SELECT Version FROM Planning.PlannerSettings WHERE Id=1) calendarVersion,@Type type,@Title title,@Scheduled isScheduled,@Recurring isRecurring,@Through completedThroughDate,
 JSON_QUERY((SELECT CONVERT(BIT,CASE WHEN COALESCE(@Mask,@Every) IS NOT NULL OR @Day IS NOT NULL THEN 1 ELSE 0 END) repeat,
 CASE WHEN @RuleStart>@Today THEN @RuleStart END ruleStart,@AllDay isAllDay,CONVERT(CHAR(5),@EndTime,108) endTime,JSON_QUERY(@Options,'$.progression') progression,JSON_QUERY(@Options,'$.clockSteps') clockSteps,
 @Day dayKind,@Mask weekdayMask,@Mode weekdayMode,@Every intervalEvery,@Unit intervalUnit,@Start intervalStartDate,CONVERT(CHAR(5),@Time,108) [time],@Same sameTimeEveryDay,
 JSON_QUERY(COALESCE(JSON_QUERY(@Options,'$.containerShifts'),N'[]')) containerShifts,JSON_QUERY(COALESCE(@Times,N'[]')) times,JSON_QUERY(COALESCE(@Dates,N'[]')) dates FOR JSON PATH,WITHOUT_ARRAY_WRAPPER)) schedule FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);
END;
