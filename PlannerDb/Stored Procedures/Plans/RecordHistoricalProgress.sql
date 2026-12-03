-- Explicit recorded progress survives ordinary occurrence pruning and source retirement.
CREATE PROCEDURE [PlanningInternal].[RecordHistoricalProgress]@Kind CHAR(1),@Id INT,@Origin DATE,@Path NVARCHAR(800),@Selected BIT
AS
BEGIN
 SET NOCOUNT ON;
 DECLARE @Hash BINARY(32)=HASHBYTES('SHA2_256',@Path);
 IF EXISTS(SELECT 1 FROM [Planning].[PlanHistoryProgress]WHERE Kind=@Kind AND Id=@Id AND Origin=@Origin AND PathHash=@Hash)
  UPDATE [Planning].[PlanHistoryProgress]SET IsCompleted=@Selected,CompletedAtUtc=CASE WHEN @Selected=1 THEN COALESCE(CompletedAtUtc,SYSUTCDATETIME())END
  WHERE Kind=@Kind AND Id=@Id AND Origin=@Origin AND PathHash=@Hash AND Path=@Path;
 ELSE INSERT [Planning].[PlanHistoryProgress](Kind,Id,Origin,PathHash,Path,IsCompleted,CompletedAtUtc)
  VALUES(@Kind,@Id,@Origin,@Hash,@Path,@Selected,CASE WHEN @Selected=1 THEN SYSUTCDATETIME()END);
END;
