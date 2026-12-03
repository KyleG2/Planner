-- A permanent reminder uses the same weekday/category and anchored interval rules as a routine.
CREATE FUNCTION PlanningInternal.AssignmentMatches(@Rule NVARCHAR(MAX),@Date DATE)
RETURNS BIT
AS
BEGIN
 IF @Rule IS NULL OR ISNULL(JSON_VALUE(@Rule,'$.repeat'),'false')<>'true' RETURN 0;
 DECLARE @Every INT=JSON_VALUE(@Rule,'$.intervalEvery'),@Start DATE=JSON_VALUE(@Rule,'$.intervalStartDate'),@Unit CHAR(1)=JSON_VALUE(@Rule,'$.intervalUnit');
 IF @Every>0 BEGIN
  IF @Date<@Start RETURN 0;
  IF @Unit IN ('D','W') RETURN IIF(DATEDIFF(DAY,@Start,@Date)%(@Every*IIF(@Unit='W',7,1))=0,1,0);
  IF @Unit='M' RETURN IIF(DATEDIFF(MONTH,@Start,@Date)%@Every=0 AND DATEADD(MONTH,DATEDIFF(MONTH,@Start,@Date),@Start)=@Date,1,0);
  RETURN IIF(DATEDIFF(YEAR,@Start,@Date)%@Every=0 AND DATEADD(YEAR,DATEDIFF(YEAR,@Start,@Date),@Start)=@Date,1,0);
 END;
 DECLARE @Bit INT=POWER(2,(DATEDIFF(DAY,'19000101',@Date)%7+7)%7),@Holiday BIT,@Work BIT,@Day CHAR(1)=JSON_VALUE(@Rule,'$.dayKind'),
  @Mask INT=JSON_VALUE(@Rule,'$.weekdayMask'),@Mode CHAR(1)=JSON_VALUE(@Rule,'$.weekdayMode');
 SELECT @Holiday=IIF(d.ManualHoliday=1 OR (s.BankHolidaysAreDaysOff=1 AND EXISTS(SELECT 1 FROM Planning.BankHolidays WHERE Region=s.BankHolidayRegion AND [Date]=@Date)),1,0),
  @Work=COALESCE(d.WorkdayOverride,CONVERT(BIT,s.WorkWeekMask & @Bit)) FROM Planning.PlannerSettings s LEFT JOIN Planning.CalendarDayOverrides d ON d.[Date]=@Date WHERE s.Id=1;
 DECLARE @Category BIT=IIF(@Day='H' AND @Holiday=1 OR @Day='W' AND @Work=1 AND @Holiday=0,1,0),@Week BIT=CONVERT(BIT,ISNULL(@Mask,0)&@Bit);
 RETURN CASE WHEN @Mask IS NULL THEN @Category WHEN @Day IS NULL THEN @Week WHEN @Mode='O' THEN @Category & @Week ELSE @Category | @Week END;
END;
