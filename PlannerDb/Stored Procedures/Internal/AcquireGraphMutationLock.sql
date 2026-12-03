/*
Purpose:
    Serialises changes to the routine/container graph so a cycle check and its
    subsequent write cannot race another graph-changing transaction.
How it works:
    Acquires the exclusive, database-scoped application lock named
    Planning.GraphMutation. Transaction ownership releases it automatically on
    COMMIT or ROLLBACK. The fixed dynamic SQL avoids an unresolved-system-object
    warning in the SQL database project; it contains no user-supplied SQL.
Precondition:
    The caller must already have an active transaction.
*/
CREATE PROCEDURE [PlanningInternal].[AcquireGraphMutationLock]
AS
BEGIN
    SET NOCOUNT ON;

    IF @@TRANCOUNT = 0
    BEGIN;
        THROW 51000, 'A transaction must be active before acquiring the planning graph lock.', 1;
    END;

    DECLARE @Command NVARCHAR(1000) = N'
        DECLARE @Result INT;

        EXECUTE @Result = sys.sp_getapplock
            @Resource = N''Planning.GraphMutation'',
            @LockMode = N''Exclusive'',
            @LockOwner = N''Transaction'',
            @LockTimeout = 10000;

        IF @Result < 0
        BEGIN
            THROW 51001, ''The planning graph is busy. Retry the operation.'', 1;
        END;';

    EXECUTE (@Command);
END;
