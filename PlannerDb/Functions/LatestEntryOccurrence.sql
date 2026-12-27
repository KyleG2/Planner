CREATE FUNCTION [PlanningInternal].[LatestEntryOccurrence] (@Id INT,@LocalNow DATETIME2)
RETURNS DATE
AS
BEGIN
    DECLARE @Date DATE=CONVERT(DATE,@LocalNow),@First DATE,@Type CHAR(1),@Recurring BIT,@Scheduled BIT,@Start TIME(0),@Same BIT,@Options NVARCHAR(MAX);
    SELECT @First=CreatedDate,@Type=[Type],@Recurring=IsRecurring,@Scheduled=IsScheduled,@Start=[Time],@Same=SameTimeEveryDay,@Options=ScheduleOptions
    FROM [Planning].[PlannerEntries] WHERE Id=@Id;
    IF @Scheduled IS NULL OR @Scheduled=0 RETURN NULL;
    WHILE @Date>=@First
    BEGIN
        IF [PlanningInternal].[EntryOccursOn](@Id,@Date)=1
        BEGIN
            IF @Type<>'T' OR @Date<CONVERT(DATE,@LocalNow) RETURN @Date;
            DECLARE @At TIME(0)=PlanningInternal.AssignmentClock(@Options,@Date,@Start);
            IF @Same=0 SELECT @At=[Start] FROM [Planning].[PlannerEntryTimes] WHERE EntryId=@Id AND Weekday=(DATEDIFF(DAY,CONVERT(DATE,'19000101'),@Date)%7+7)%7;
            SELECT @At=[Time] FROM Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date]=@Date AND OverrideTime=1;
            IF @At IS NULL OR @At<=CONVERT(TIME,@LocalNow) RETURN @Date;
        END;
        SET @Date=DATEADD(DAY,-1,@Date);
    END;
    RETURN NULL;
END;
