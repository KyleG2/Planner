-- Draft autosaves never alter active planning definitions. The graph lock serializes publish
-- with existing writers, while rowversion protects the draft itself across tabs and devices.
CREATE PROCEDURE [Planning].[EditorDraft]
    @Action VARCHAR(10),@Id UNIQUEIDENTIFIER,@Kind CHAR(1)=NULL,@SourceId INT=NULL,
    @ExpectedVersion BINARY(8)=NULL,@Original NVARCHAR(MAX)=NULL,@Working NVARCHAR(MAX)=NULL,
    @SourceVersion BINARY(8)=NULL,@TimingVersion BINARY(8)=NULL,@CalendarVersion BINARY(8)=NULL,@Payload NVARCHAR(MAX)=NULL
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        IF @Action='Begin'
        BEGIN
            IF @Kind NOT IN ('R','E') OR ISJSON(@Original,OBJECT)<>1 OR ISJSON(@Working,OBJECT)<>1 THROW 51800,'Provide a valid structural draft.',1;
            DECLARE @OpenId UNIQUEIDENTIFIER;
            IF EXISTS(SELECT 1 FROM [Planning].[EditorDrafts] WHERE Id=@Id AND (Kind<>@Kind OR SourceId<>@SourceId OR (SourceId IS NULL AND @SourceId IS NOT NULL) OR (SourceId IS NOT NULL AND @SourceId IS NULL))) THROW 51800,'A creation identity belongs to its original draft source.',1;
            SELECT @OpenId=Id FROM [Planning].[EditorDrafts] WHERE Kind=@Kind AND SourceId=@SourceId AND [State]='Open';
            IF @OpenId IS NOT NULL SET @Id=@OpenId;
            IF NOT EXISTS(SELECT 1 FROM [Planning].[EditorDrafts] WHERE Id=@Id)
            BEGIN
                DECLARE @CurrentSource BINARY(8);
                IF @SourceId IS NOT NULL
                BEGIN
                    IF @Kind='R' SELECT @CurrentSource=Version FROM [Planning].[Routines] WHERE Id=@SourceId;
                    ELSE SELECT @CurrentSource=Version FROM [Planning].[PlannerEntries] WHERE Id=@SourceId;
                    IF @CurrentSource IS NULL THROW 51803,'This source is unavailable.',1;
                    IF @SourceVersion IS NULL OR @SourceVersion<>@CurrentSource THROW 51801,'The source changed while opening the draft.',1;
                    DECLARE @CurrentTiming BINARY(8);
                    SELECT @CurrentTiming=Version FROM [Planning].[PlanTimings] WHERE Kind=@Kind AND Id=@SourceId;
                    IF (@TimingVersion IS NULL AND @CurrentTiming IS NOT NULL) OR (@TimingVersion IS NOT NULL AND (@CurrentTiming IS NULL OR @TimingVersion<>@CurrentTiming)) THROW 51801,'Planned times changed while opening the draft.',1;
                END;
                INSERT [Planning].[EditorDrafts](Id,Kind,SourceId,Original,Working,SourceVersion,TimingVersion,CalendarVersion)
                VALUES(@Id,@Kind,@SourceId,@Original,@Working,@SourceVersion,@TimingVersion,@CalendarVersion);
            END;
        END
        ELSE
        BEGIN
            DECLARE @State VARCHAR(10),@Current BINARY(8);
            SELECT @State=[State],@Current=Version FROM [Planning].[EditorDrafts] WHERE Id=@Id;
            IF @Current IS NULL THROW 51803,'This draft is unavailable.',1;
            IF @Action<>'Read' AND NOT(@Action='Commit' AND @State='Committed')
            BEGIN
                IF @State<>'Open' THROW 51800,'This draft is already closed. Review its result before editing again.',1;
                IF @ExpectedVersion IS NULL OR @ExpectedVersion<>@Current THROW 51801,'This draft changed in another tab. Reload to review it.',1;
                IF @Action='Save'
                BEGIN
                    IF ISJSON(@Working,OBJECT)<>1 THROW 51800,'Provide the working draft.',1;
                    UPDATE [Planning].[EditorDrafts] SET Working=@Working,UpdatedOnUtc=SYSUTCDATETIME() WHERE Id=@Id;
                END
                ELSE IF @Action='Discard' UPDATE [Planning].[EditorDrafts] SET [State]='Discarded',UpdatedOnUtc=SYSUTCDATETIME() WHERE Id=@Id;
                ELSE IF @Action='Commit' EXEC [PlanningInternal].[CommitStructuralDraft] @DraftId=@Id,@Payload=@Payload;
                ELSE THROW 51800,'Choose a valid draft action.',1;
            END;
        END;
        COMMIT TRANSACTION;
        SELECT (SELECT Id,Kind,SourceId,[State],JSON_QUERY(Original) Original,JSON_QUERY(Working) Working,Version,ResultId
            FROM [Planning].[EditorDrafts] WHERE Id=@Id FOR JSON PATH,WITHOUT_ARRAY_WRAPPER,INCLUDE_NULL_VALUES);
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
