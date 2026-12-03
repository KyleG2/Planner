-- PlannerDb/Stored Procedures/Plans/CheckPlanItem.sql
-- Records or clears completion of one routine leaf path for an origin date. DayPlanService
-- revalidates the displayed action; this procedure persists its identity and completion sequence.

CREATE PROCEDURE [Planning].[CheckPlanItem] @Kind CHAR(1),@Id INT,@Origin DATE,@Path NVARCHAR(800),@Selected BIT
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        IF @Kind NOT IN ('R','E') OR LEN(@Path)=0 OR @Selected IS NULL
            OR (@Kind='R' AND NOT EXISTS(SELECT 1 FROM [Planning].[Routines] WHERE Id=@Id))
            OR (@Kind='E' AND NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntries] WHERE Id=@Id))
            THROW 51600,'This plan no longer exists.',1;
        DELETE FROM [Planning].[PlanCompletions] WHERE Kind=@Kind AND Id=@Id AND Origin=@Origin AND Path=@Path AND @Selected=0;
        IF @Selected=1 AND NOT EXISTS(SELECT 1 FROM [Planning].[PlanCompletions] WHERE Kind=@Kind AND Id=@Id AND Origin=@Origin AND Path=@Path)
            INSERT [Planning].[PlanCompletions](Kind,Id,Origin,Path) VALUES(@Kind,@Id,@Origin,@Path);
        EXEC [PlanningInternal].[RecordHistoricalProgress]@Kind,@Id,@Origin,@Path,@Selected;
        COMMIT;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK;
        THROW;
    END CATCH;
END;
