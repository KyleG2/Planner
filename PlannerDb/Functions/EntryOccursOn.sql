CREATE FUNCTION [PlanningInternal].[EntryOccursOn] (@Id INT, @Date DATE)
RETURNS BIT
AS
BEGIN
    DECLARE @Created DATE,@Scheduled BIT,@Recurring BIT,@Fixed DATE,@Kind CHAR(1),@Mask INT,@Mode CHAR(1),@Override BIT;
    SELECT @Created=CreatedDate,@Scheduled=IsScheduled,@Recurring=IsRecurring,@Fixed=[Date],@Kind=DayKind,@Mask=WeekdayMask,@Mode=WeekdayMode
    FROM [Planning].[PlannerEntries] WHERE Id=@Id;
    IF @Scheduled IS NULL OR @Scheduled=0 OR @Date<@Created RETURN 0;
    IF @Recurring=0 RETURN CASE WHEN @Date=@Fixed THEN 1 ELSE 0 END;
    SELECT @Override=IsIncluded FROM [Planning].[PlannerEntryDates] WHERE EntryId=@Id AND [Date]=@Date;
    IF @Override IS NOT NULL RETURN @Override;
    IF EXISTS(SELECT 1 FROM [Planning].[PlannerEntries] WHERE Id=@Id AND [Type]='R' AND CompletedThroughDate=@Date AND CompletedSnapshot IS NOT NULL) RETURN 1;
    IF EXISTS(SELECT 1 FROM Planning.PlannerEntries WHERE Id=@Id AND RuleFrom>@Date) RETURN 0;
    DECLARE @Every INT,@Unit CHAR(1),@Start DATE,@Distance INT;
    SELECT @Every=IntervalEvery,@Unit=IntervalUnit,@Start=IntervalStartDate FROM [Planning].[PlannerEntries] WHERE Id=@Id;
    IF @Every IS NOT NULL
    BEGIN
        IF @Date<@Start RETURN 0;
        IF @Unit IN ('D','W') RETURN CASE WHEN DATEDIFF(DAY,@Start,@Date)%(@Every*CASE WHEN @Unit='W' THEN 7 ELSE 1 END)=0 THEN 1 ELSE 0 END;
        IF @Unit='M'
        BEGIN
            SET @Distance=DATEDIFF(MONTH,@Start,@Date);
            RETURN CASE WHEN @Distance%@Every=0 AND @Date=DATEADD(MONTH,@Distance,@Start) THEN 1 ELSE 0 END;
        END;
        SET @Distance=DATEDIFF(YEAR,@Start,@Date);
        RETURN CASE WHEN @Distance%@Every=0 AND @Date=DATEADD(YEAR,@Distance,@Start) THEN 1 ELSE 0 END;
    END;
    DECLARE @Bit INT=CONVERT(INT,POWER(2,(DATEDIFF(DAY,CONVERT(DATE,'19000101'),@Date)%7+7)%7)), @Holiday BIT=0,@Workday BIT=0;
    SELECT @Holiday=CASE WHEN EXISTS(SELECT 1 FROM [Planning].[CalendarDayOverrides] WHERE [Date]=@Date AND ManualHoliday=1)
        OR (s.BankHolidaysAreDaysOff=1 AND EXISTS(SELECT 1 FROM [Planning].[BankHolidays] WHERE [Date]=@Date AND Region=s.BankHolidayRegion)) THEN 1 ELSE 0 END,
        @Workday=COALESCE((SELECT WorkdayOverride FROM [Planning].[CalendarDayOverrides] WHERE [Date]=@Date),CASE WHEN (s.WorkWeekMask & @Bit)<>0 THEN 1 ELSE 0 END)
    FROM [Planning].[PlannerSettings] s WHERE Id=1;
    IF @Holiday=1 SET @Workday=0;
    DECLARE @Category BIT=CASE WHEN @Kind='W' THEN @Workday WHEN @Kind='H' THEN @Holiday ELSE 0 END,@Weekday BIT=CASE WHEN (@Mask & @Bit)<>0 THEN 1 ELSE 0 END;
    RETURN CASE WHEN @Mask IS NULL THEN @Category WHEN @Kind IS NULL THEN @Weekday
        WHEN @Mode='O' THEN CASE WHEN @Category=1 AND @Weekday=1 THEN 1 ELSE 0 END
        ELSE CASE WHEN @Category=1 OR @Weekday=1 THEN 1 ELSE 0 END END;
END;
