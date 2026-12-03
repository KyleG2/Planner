-- No direct table grants are required merely to validate a draft's source versions.
CREATE PROCEDURE [Planning].[EditorDraftSource] @Kind CHAR(1),@Id INT
AS
BEGIN
    SET NOCOUNT ON;
    IF @@TRANCOUNT=0 THROW 51800,'A planning transaction is required.',1;
    DECLARE @Source BINARY(8),@Timing BINARY(8);
    IF @Kind='R' SELECT @Source=Version FROM [Planning].[Routines] WHERE Id=@Id;
    ELSE IF @Kind='E' SELECT @Source=Version FROM [Planning].[PlannerEntries] WHERE Id=@Id;
    ELSE THROW 51800,'Choose a valid planning source.',1;
    SELECT @Timing=Version FROM [Planning].[PlanTimings] WHERE Kind=@Kind AND Id=@Id;
    SELECT @Source SourceVersion,@Timing TimingVersion;
END;
