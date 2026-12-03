-- Shared transaction lock for both EF and stored-procedure planning operations.
CREATE PROCEDURE [Planning].[LockPlanningGraph]
AS
BEGIN
    SET NOCOUNT ON;
    IF @@TRANCOUNT=0 THROW 51800,'A planning transaction is required.',1;
    EXEC [PlanningInternal].[AcquireGraphMutationLock];
END;
