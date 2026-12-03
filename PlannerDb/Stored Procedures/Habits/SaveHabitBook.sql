-- PlannerDb/Stored Procedures/Habits/SaveHabitBook.sql
-- Versioned tracker/template definition persistence used inside HabitRepository transactions.
-- Monthly trackers and independent templates share the table; HabitService validates frozen-
-- record/layout rules before this call.

CREATE PROCEDURE [Planning].[SaveHabitBook]
    @Id UNIQUEIDENTIFIER,@Month DATE=NULL,@Title NVARCHAR(100),@TimeZoneId NVARCHAR(100),@Definitions NVARCHAR(MAX),@ExpectedVersion BINARY(8)=NULL,@Delete BIT=0
AS
BEGIN
    SET NOCOUNT ON;
    IF @@TRANCOUNT=0 THROW 51000,'A transaction is required.',1;
    EXEC [PlanningInternal].[AcquireGraphMutationLock];
    DECLARE @Current BINARY(8),@OldMonth DATE;
    SELECT @Current=Version,@OldMonth=[Month] FROM [Planning].[HabitBooks] WHERE Id=@Id;
    IF (@Current IS NOT NULL AND (@ExpectedVersion IS NULL OR @Current<>@ExpectedVersion)) OR (@Current IS NULL AND @ExpectedVersion IS NOT NULL)
        THROW 51701,'This tracker changed. Reload before editing.',1;
    IF @Delete=1
    BEGIN
        IF @Current IS NULL THROW 51703,'This template no longer exists.',1;
        IF @OldMonth IS NOT NULL THROW 51700,'Only templates can be deleted here.',1;
        DELETE [Planning].[HabitBooks] WHERE Id=@Id; RETURN;
    END;
    -- Retired identities and dated revisions preserve records. The service enforces twelve active
    -- habits per date; the larger retained bound permits additions after retirement.
    IF ISJSON(@Definitions,ARRAY)<>1 OR (SELECT COUNT(*) FROM OPENJSON(@Definitions))>128 THROW 51700,'A tracker can retain up to 128 historical habit identities.',1;
    IF @Current IS NULL
        INSERT [Planning].[HabitBooks](Id,[Month],Title,TimeZoneId,Definitions) VALUES(@Id,@Month,@Title,@TimeZoneId,@Definitions);
    ELSE
    BEGIN
        IF (@OldMonth<>@Month) OR (@OldMonth IS NULL AND @Month IS NOT NULL) OR (@OldMonth IS NOT NULL AND @Month IS NULL)
            THROW 51700,'A tracker cannot change its month.',1;
        UPDATE [Planning].[HabitBooks] SET Title=@Title,Definitions=@Definitions,ModifiedOnUtc=SYSUTCDATETIME() WHERE Id=@Id;
        DELETE r FROM [Planning].[HabitRecords] r WHERE BookId=@Id AND NOT EXISTS(SELECT 1 FROM OPENJSON(@Definitions) WITH(Id UNIQUEIDENTIFIER '$.id') d WHERE d.Id=r.HabitId);
    END;
END;
