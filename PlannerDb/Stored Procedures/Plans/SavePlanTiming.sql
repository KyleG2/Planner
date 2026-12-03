-- PlannerDb/Stored Procedures/Plans/SavePlanTiming.sql
-- Atomic Times & order persistence. Checks both source and timing versions, applies owned sibling
-- orders and stores minute offsets under the graph lock; referenced routines retain their
-- independent definitions.

CREATE PROCEDURE [Planning].[SavePlanTiming] @Kind CHAR(1),@Id INT,@ExpectedVersion BINARY(8)=NULL,@SourceVersion BINARY(8),@Times NVARCHAR(MAX),@Orders NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        DECLARE @Version BINARY(8),@Current BINARY(8),@Owner UNIQUEIDENTIFIER=CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId'));
        SELECT @Version=Version FROM [Planning].[PlanTimings] WHERE Kind=@Kind AND Id=@Id;
        IF @Kind='R' SELECT @Current=Version FROM [Planning].[Routines] WHERE Id=@Id;
        IF @Kind='E' SELECT @Current=Version FROM [Planning].[PlannerEntries] WHERE Id=@Id;
        IF @Current IS NULL THROW 51603,'This plan no longer exists.',1;
        IF @Current<>@SourceVersion OR (@Version IS NULL AND @ExpectedVersion IS NOT NULL) OR (@Version IS NOT NULL AND (@ExpectedVersion IS NULL OR @Version<>@ExpectedVersion)) THROW 51601,'This plan has changed. Reload before editing.',1;
        IF ISJSON(@Times,OBJECT)<>1 OR ISJSON(@Orders,ARRAY)<>1 OR EXISTS(SELECT 1 FROM OPENJSON(@Times) WHERE TRY_CONVERT(INT,value) IS NULL OR TRY_CONVERT(INT,value) NOT BETWEEN 0 AND 44639) THROW 51600,'Choose valid item times.',1;
        DECLARE @Parent NVARCHAR(80),@Keys NVARCHAR(MAX),@ParentId INT,@Resolved INT;
        DECLARE parents CURSOR LOCAL FAST_FORWARD FOR SELECT Parent,Keys FROM OPENJSON(@Orders) WITH (Parent NVARCHAR(80) '$.parent',Keys NVARCHAR(MAX) '$.keys' AS JSON);
        OPEN parents; FETCH NEXT FROM parents INTO @Parent,@Keys;
        WHILE @@FETCH_STATUS=0
        BEGIN
            IF @Kind='R'
            BEGIN
                DECLARE @Order [Planning].[ItemPositionList];
                DELETE @Order;
                INSERT @Order(Id,Position) SELECT CONVERT(INT,SUBSTRING(value,2,30)),CONVERT(INT,[key])+1 FROM OPENJSON(@Keys);
                IF @Parent=N'root' EXEC [Planning].[ReorderRoutineItems] @ParentRoutineId=@Id,@Order=@Order;
                ELSE
                BEGIN
                    SET @ParentId=NULL;
                    IF LEFT(@Parent,1)='r' SELECT @ParentId=ContainerId FROM [Planning].[RoutineItems] WHERE Id=TRY_CONVERT(INT,SUBSTRING(@Parent,2,30)) AND ParentRoutineId=@Id;
                    IF LEFT(@Parent,1)='c' SELECT @ParentId=ContainerId FROM [Planning].[ContainerItems] WHERE Id=TRY_CONVERT(INT,SUBSTRING(@Parent,2,30));
                    SET @Resolved=NULL;
                    IF @ParentId IS NOT NULL EXEC [PlanningInternal].[ResolveOwningRoutineId] @ContainerId=@ParentId,@RoutineId=@Resolved OUTPUT;
                    IF @ParentId IS NULL OR @Resolved<>@Id THROW 51600,'Choose a container in this routine.',1;
                    EXEC [Planning].[ReorderContainerItems] @ParentContainerId=@ParentId,@Order=@Order;
                END
            END
            ELSE
            BEGIN
                IF @Parent<>N'root' THROW 51600,'To-dos can move only within their list.',1;
                DECLARE @List TABLE(Id UNIQUEIDENTIFIER PRIMARY KEY,Position INT UNIQUE);
                DELETE @List;
                INSERT @List SELECT CONVERT(UNIQUEIDENTIFIER,SUBSTRING(value,2,80)),CONVERT(INT,[key])+1 FROM OPENJSON(@Keys);
                IF (SELECT COUNT(*) FROM @List)<>(SELECT COUNT(*) FROM [Planning].[PlannerEntryItems] WHERE EntryId=@Id) OR EXISTS(SELECT 1 FROM @List l WHERE NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntryItems] i WHERE EntryId=@Id AND i.Id=l.Id)) THROW 51600,'Reload the list before reordering.',1;
                UPDATE [Planning].[PlannerEntryItems] SET Position=Position+10000 WHERE EntryId=@Id;
                UPDATE i SET Position=l.Position FROM [Planning].[PlannerEntryItems] i JOIN @List l ON l.Id=i.Id WHERE i.EntryId=@Id;
                UPDATE [Planning].[PlannerEntries] SET ModifiedOnUtc=SYSUTCDATETIME() WHERE Id=@Id;
            END
            FETCH NEXT FROM parents INTO @Parent,@Keys;
        END
        CLOSE parents; DEALLOCATE parents;
        IF @Version IS NULL INSERT [Planning].[PlanTimings](Kind,Id,Times) VALUES(@Kind,@Id,@Times);
        ELSE UPDATE [Planning].[PlanTimings] SET Times=@Times WHERE Kind=@Kind AND Id=@Id;
        IF @Kind='R' UPDATE [Planning].[Routines] SET ModifiedOn=SYSUTCDATETIME() WHERE Id=@Id;
        IF @Kind='E' AND EXISTS(SELECT 1 FROM [Planning].[PlannerEntries] WHERE Id=@Id AND SameTimeEveryDay=1 AND [Type]<>'P')
            UPDATE [Planning].[PlannerEntries] SET [Time]=CASE WHEN JSON_VALUE(@Times,'$.root') IS NULL THEN NULL ELSE DATEADD(MINUTE,CONVERT(INT,JSON_VALUE(@Times,'$.root'))%1440,CONVERT(TIME(0),'00:00')) END WHERE Id=@Id;
        COMMIT;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK;
        THROW;
    END CATCH;
END;
