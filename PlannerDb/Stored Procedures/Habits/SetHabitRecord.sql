-- PlannerDb/Stored Procedures/Habits/SetHabitRecord.sql
-- Writes a dated value/automatic fingerprint for a habit identity present in the book JSON. The
-- caller holds the transaction through source evaluation; HabitService owns correction-window and
-- explicit-choice validation.

CREATE PROCEDURE [Planning].[SetHabitRecord]
    @BookId UNIQUEIDENTIFIER,@HabitId UNIQUEIDENTIFIER,@Date DATE,@Value NVARCHAR(16)=NULL,@AutoState NVARCHAR(80)=NULL
AS
BEGIN
    SET NOCOUNT ON;
    IF @@TRANCOUNT=0 THROW 51000,'A transaction is required.',1;
    EXEC [PlanningInternal].[AcquireGraphMutationLock];
    IF NOT EXISTS(SELECT 1 FROM [Planning].[HabitBooks] b CROSS APPLY OPENJSON(b.Definitions)
        WITH(Id UNIQUEIDENTIFIER '$.id',EffectiveFrom DATE '$.effectiveFrom',RetiredFrom DATE '$.retiredFrom') h
        WHERE b.Id=@BookId AND h.Id=@HabitId AND b.[Month]=DATEFROMPARTS(YEAR(@Date),MONTH(@Date),1)
        AND (h.EffectiveFrom IS NULL OR h.EffectiveFrom<=@Date) AND (h.RetiredFrom IS NULL OR @Date<h.RetiredFrom))
        THROW 51703,'This habit or month no longer exists.',1;
    UPDATE [Planning].[HabitRecords] SET [Value]=@Value,AutoState=@AutoState WHERE BookId=@BookId AND HabitId=@HabitId AND [Date]=@Date;
    IF @@ROWCOUNT=0 INSERT [Planning].[HabitRecords](BookId,HabitId,[Date],[Value],AutoState) VALUES(@BookId,@HabitId,@Date,@Value,@AutoState);
END;
