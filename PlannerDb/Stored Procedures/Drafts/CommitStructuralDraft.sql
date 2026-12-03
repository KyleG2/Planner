-- Called only inside EditorDraft's graph-locked transaction. Every nested planning command stays
-- in that transaction: failures roll back the entire definition and retain the previously saved draft.
CREATE PROCEDURE [PlanningInternal].[CommitStructuralDraft] @DraftId UNIQUEIDENTIFIER,@Payload NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    IF @@TRANCOUNT=0 THROW 51800,'Publishing requires a transaction.',1;
    DECLARE @Kind CHAR(1),@Id INT,@Base BINARY(8),@TimingBase BINARY(8),@Calendar BINARY(8),@Current BINARY(8),@TimingCurrent BINARY(8);
    SELECT @Kind=Kind,@Id=SourceId,@Base=SourceVersion,@TimingBase=TimingVersion,@Calendar=CalendarVersion FROM [Planning].[EditorDrafts] WHERE Id=@DraftId AND [State]='Open';
    IF @Kind IS NULL OR ISJSON(@Payload,OBJECT)<>1 THROW 51803,'This draft is unavailable.',1;
    IF @Id IS NOT NULL
    BEGIN
        IF @Kind='R' SELECT @Current=Version FROM [Planning].[Routines] WHERE Id=@Id;
        ELSE SELECT @Current=Version FROM [Planning].[PlannerEntries] WHERE Id=@Id;
        IF @Current IS NULL THROW 51803,'The saved definition no longer exists.',1;
        IF @Base IS NULL OR @Base<>@Current THROW 51801,'The saved definition changed. Review your draft against the latest version.',1;
        SELECT @TimingCurrent=Version FROM [Planning].[PlanTimings] WHERE Kind=@Kind AND Id=@Id;
        IF (@TimingBase IS NULL AND @TimingCurrent IS NOT NULL) OR (@TimingBase IS NOT NULL AND (@TimingCurrent IS NULL OR @TimingBase<>@TimingCurrent)) THROW 51801,'Planned times changed. Review before saving.',1;
    END;
    IF EXISTS(SELECT 1 FROM OPENJSON(@Payload,'$.references') WITH(Id INT '$.id',Expected VARCHAR(18) '$.version',TimingExpected VARCHAR(18) '$.timingVersion') x
        LEFT JOIN [Planning].[Routines] r ON r.Id=x.Id LEFT JOIN [Planning].[PlanTimings] t ON t.Kind='R' AND t.Id=x.Id
        WHERE r.Id IS NULL OR TRY_CONVERT(BINARY(8),x.Expected,1) IS NULL OR r.Version<>TRY_CONVERT(BINARY(8),x.Expected,1)
        OR (x.TimingExpected IS NULL AND t.Version IS NOT NULL) OR (x.TimingExpected IS NOT NULL AND (t.Version IS NULL OR t.Version<>TRY_CONVERT(BINARY(8),x.TimingExpected,1))))
        THROW 51801,'A linked or copied source changed. Review it before publishing.',1;
    -- Copies are values with fresh item identities. Source provenance is checked once more under
    -- the shared lock so a different tab cannot change the acknowledged source during publication.
    IF EXISTS(SELECT 1 FROM OPENJSON(@Payload,'$.copies') WITH(DraftId UNIQUEIDENTIFIER '$.draftId',Expected VARCHAR(18) '$.version') x
        LEFT JOIN [Planning].[EditorDrafts] d ON d.Id=x.DraftId
        LEFT JOIN [Planning].[Routines] r ON d.Kind='R' AND r.Id=d.SourceId
        LEFT JOIN [Planning].[PlannerEntries] e ON d.Kind='E' AND e.Id=d.SourceId
        LEFT JOIN [Planning].[PlanTimings] t ON t.Kind=d.Kind AND t.Id=d.SourceId
        WHERE d.Id IS NULL OR TRY_CONVERT(BINARY(8),x.Expected,1) IS NULL OR d.Version<>TRY_CONVERT(BINARY(8),x.Expected,1)
        OR (d.SourceId IS NOT NULL AND (COALESCE(r.Version,e.Version) IS NULL OR COALESCE(r.Version,e.Version)<>d.SourceVersion))
        OR (d.TimingVersion IS NULL AND t.Version IS NOT NULL) OR (d.TimingVersion IS NOT NULL AND (t.Version IS NULL OR t.Version<>d.TimingVersion)))
        THROW 51801,'A copied source changed. Copy it again before publishing.',1;
    DECLARE @Title NVARCHAR(150)=JSON_VALUE(@Payload,'$.title'),@Type NVARCHAR(50)=JSON_VALUE(@Payload,'$.type');
    DECLARE @Nodes TABLE([Key] NVARCHAR(80) PRIMARY KEY,ParentKey NVARCHAR(80),Position INT,Depth INT,Kind NVARCHAR(20),Title NVARCHAR(300),ContainerId INT,ReferenceId INT,Start INT,Weight DECIMAL(8,2),Sets INT,Rest INT);
    DECLARE @Old TABLE([Key] NVARCHAR(80) PRIMARY KEY,ParentKey NVARCHAR(80),Depth INT,ContainerId INT);
    INSERT @Nodes SELECT * FROM OPENJSON(@Payload,'$.nodes') WITH([Key] NVARCHAR(80) '$.key',ParentKey NVARCHAR(80) '$.parentKey',Position INT '$.position',Depth INT '$.depth',Kind NVARCHAR(20) '$.kind',Title NVARCHAR(300) '$.title',ContainerId INT '$.containerId',ReferenceId INT '$.referenceId',Start INT '$.start',Weight DECIMAL(8,2) '$.weight',Sets INT '$.sets',Rest INT '$.rest');
    INSERT @Old SELECT * FROM OPENJSON(@Payload,'$.oldNodes') WITH([Key] NVARCHAR(80) '$.key',ParentKey NVARCHAR(80) '$.parentKey',Depth INT '$.depth',ContainerId INT '$.containerId');
    DECLARE @Map TABLE([Key] NVARCHAR(80) PRIMARY KEY,PlacementId INT,ContainerId INT,Prefix CHAR(1));
    INSERT @Map VALUES(N'root',NULL,NULL,'r');
    DECLARE @Empty [Planning].[ItemPositionList],@Order [Planning].[ItemPositionList];
    IF @Kind='E'
    BEGIN
        DECLARE @Definition NVARCHAR(MAX)=JSON_QUERY(@Payload,'$.definition');
        EXEC [Planning].[SavePlannerEntry] @Id=@Id OUTPUT,@CreationToken=@DraftId,@ExpectedVersion=@Base,@CalendarVersion=@Calendar,@Definition=@Definition;
        INSERT @Map([Key],Prefix) SELECT [Key],'i' FROM @Nodes;
    END
    ELSE
    BEGIN
        IF @Id IS NULL EXEC [Planning].[CreateRoutine] @Name=@Title,@TypeCode=@Type,@Id=@Id OUTPUT;
        ELSE
        BEGIN
            IF NOT EXISTS(SELECT 1 FROM [Planning].[Routines] r JOIN [Planning].[RoutineTypes] t ON t.Id=r.TypeId WHERE r.Id=@Id AND t.Code=@Type) THROW 51800,'A routine keeps its type.',1;
            EXEC [Planning].[ApplyRoutineEdit] @RoutineId=@Id,@Action='RenameRoutine',@ExpectedVersion=@Current,@Order=@Empty,@Value=@Title;
        END;
        INSERT @Map SELECT [Key],TRY_CONVERT(INT,SUBSTRING([Key],2,78)),ContainerId,LEFT([Key],1) FROM @Old;
        DECLARE @Key NVARCHAR(80),@ParentKey NVARCHAR(80),@Parent INT,@Item INT,@NodeKind NVARCHAR(20),@Value NVARCHAR(300),@Reference INT,@Position INT,@Weight DECIMAL(8,2),@Sets INT,@Rest INT,@Container INT;
        DECLARE removals CURSOR LOCAL FAST_FORWARD FOR SELECT o.[Key],o.ParentKey FROM @Old o WHERE NOT EXISTS(SELECT 1 FROM @Nodes n WHERE n.[Key]=o.[Key]) ORDER BY o.Depth DESC;
        OPEN removals; FETCH NEXT FROM removals INTO @Key,@ParentKey;
        WHILE @@FETCH_STATUS=0
        BEGIN
            SELECT @Parent=ContainerId FROM @Map WHERE [Key]=@ParentKey;
            SELECT @Item=PlacementId FROM @Map WHERE [Key]=@Key;
            SELECT @Current=Version FROM [Planning].[Routines] WHERE Id=@Id;
            EXEC [Planning].[ApplyRoutineEdit] @RoutineId=@Id,@Action='Remove',@ExpectedVersion=@Current,@Order=@Empty,@ParentContainerId=@Parent,@ItemId=@Item;
            FETCH NEXT FROM removals INTO @Key,@ParentKey;
        END;
        CLOSE removals; DEALLOCATE removals;
        DECLARE nodes CURSOR LOCAL FAST_FORWARD FOR SELECT [Key],ParentKey,Kind,Title,ReferenceId,Weight,Sets,Rest FROM @Nodes ORDER BY Depth,ParentKey,Position;
        OPEN nodes; FETCH NEXT FROM nodes INTO @Key,@ParentKey,@NodeKind,@Value,@Reference,@Weight,@Sets,@Rest;
        WHILE @@FETCH_STATUS=0
        BEGIN
            SET @Parent=NULL;SET @Item=NULL;SET @Container=NULL;
            SELECT @Parent=ContainerId FROM @Map WHERE [Key]=@ParentKey;
            SELECT @Item=PlacementId FROM @Map WHERE [Key]=@Key;
            SELECT @Current=Version FROM [Planning].[Routines] WHERE Id=@Id;
            IF @Item IS NULL
            BEGIN
                IF @Type='Gym' SELECT @Position=COUNT(*)+1 FROM [Planning].[GymRoutineItems] WHERE RoutineId=@Id;
                ELSE IF @Parent IS NULL SELECT @Position=COUNT(*)+1 FROM [Planning].[RoutineItems] WHERE ParentRoutineId=@Id;
                ELSE SELECT @Position=COUNT(*)+1 FROM [Planning].[ContainerItems] WHERE ParentContainerId=@Parent;
                DECLARE @AddKind NVARCHAR(20)=CASE WHEN @NodeKind='Reference' THEN N'Routine' ELSE @NodeKind END;
                EXEC [Planning].[ApplyRoutineEdit] @RoutineId=@Id,@Action='Add',@ExpectedVersion=@Current,@Order=@Empty,@ParentContainerId=@Parent,@Kind=@AddKind,@Value=@Value,@Position=@Position,@SourceId=@Reference,@Weight=@Weight,@Sets=@Sets,@RestAfterSets=@Rest;
                IF @Type='Gym' SELECT @Item=Id FROM [Planning].[GymRoutineItems] WHERE RoutineId=@Id AND Position=@Position;
                ELSE IF @Parent IS NULL SELECT @Item=Id,@Container=ContainerId FROM [Planning].[RoutineItems] WHERE ParentRoutineId=@Id AND Position=@Position;
                ELSE SELECT @Item=Id,@Container=ContainerId FROM [Planning].[ContainerItems] WHERE ParentContainerId=@Parent AND Position=@Position;
                INSERT @Map VALUES(@Key,@Item,@Container,CASE WHEN @Type='Gym' THEN 'g' WHEN @Parent IS NULL THEN 'r' ELSE 'c' END);
            END
            ELSE IF @NodeKind='Exercise'
                EXEC [Planning].[ApplyRoutineEdit] @RoutineId=@Id,@Action='UpdateExercise',@ExpectedVersion=@Current,@Order=@Empty,@ItemId=@Item,@Value=@Value,@Weight=@Weight,@Sets=@Sets,@RestAfterSets=@Rest;
            ELSE IF @NodeKind IN ('Step','Container')
                EXEC [Planning].[ApplyRoutineEdit] @RoutineId=@Id,@Action='RenameItem',@ExpectedVersion=@Current,@Order=@Empty,@ParentContainerId=@Parent,@ItemId=@Item,@Value=@Value;
            FETCH NEXT FROM nodes INTO @Key,@ParentKey,@NodeKind,@Value,@Reference,@Weight,@Sets,@Rest;
        END;
        CLOSE nodes;DEALLOCATE nodes;
        DECLARE parents CURSOR LOCAL FAST_FORWARD FOR SELECT DISTINCT ParentKey FROM @Nodes;
        OPEN parents;FETCH NEXT FROM parents INTO @ParentKey;
        WHILE @@FETCH_STATUS=0
        BEGIN
            SET @Parent=NULL;SELECT @Parent=ContainerId FROM @Map WHERE [Key]=@ParentKey;
            DELETE @Order;INSERT @Order SELECT m.PlacementId,n.Position FROM @Nodes n JOIN @Map m ON m.[Key]=n.[Key] WHERE n.ParentKey=@ParentKey;
            SELECT @Current=Version FROM [Planning].[Routines] WHERE Id=@Id;
            EXEC [Planning].[ApplyRoutineEdit] @RoutineId=@Id,@Action='Reorder',@ExpectedVersion=@Current,@Order=@Order,@ParentContainerId=@Parent;
            FETCH NEXT FROM parents INTO @ParentKey;
        END;
        CLOSE parents;DEALLOCATE parents;
    END;
    -- Map temporary routine-placement keys to their committed IDs without modifying reference sources.
    DECLARE @TimeParts NVARCHAR(MAX),@RootTime INT=TRY_CONVERT(INT,JSON_VALUE(@Payload,'$.rootStart')),@Times NVARCHAR(MAX);
    SELECT @TimeParts=STRING_AGG(CONVERT(NVARCHAR(MAX),N'"'+STRING_ESCAPE(CASE WHEN @Kind='E' THEN n.[Key] ELSE m.Prefix+CONVERT(NVARCHAR(20),m.PlacementId) END,'json')+N'":'+CONVERT(NVARCHAR(20),n.Start)),N',')
        FROM @Nodes n JOIN @Map m ON m.[Key]=n.[Key] WHERE n.Start IS NOT NULL;
    SET @Times=N'{'+CASE WHEN @RootTime IS NULL THEN N'' ELSE N'"root":'+CONVERT(NVARCHAR(20),@RootTime)+CASE WHEN @TimeParts IS NULL THEN N'' ELSE N',' END END+COALESCE(@TimeParts,N'')+N'}';
    IF @Kind='R' OR @Type IN ('O','R','P')
    BEGIN
        IF @Kind='R' SELECT @Current=Version FROM [Planning].[Routines] WHERE Id=@Id;
        ELSE SELECT @Current=Version FROM [Planning].[PlannerEntries] WHERE Id=@Id;
        EXEC [Planning].[SavePlanTiming] @Kind=@Kind,@Id=@Id,@ExpectedVersion=@TimingCurrent,@SourceVersion=@Current,@Times=@Times,@Orders=N'[]';
    END;
    DECLARE @Assignment NVARCHAR(MAX)=JSON_QUERY(@Payload,'$.schedule');
    IF @Assignment IS NOT NULL EXEC PlanningInternal.SaveAssignment @Kind,@Id,@Calendar,@Assignment;
    UPDATE [Planning].[EditorDrafts] SET [State]='Committed',ResultId=@Id,UpdatedOnUtc=SYSUTCDATETIME() WHERE Id=@DraftId;
END;
