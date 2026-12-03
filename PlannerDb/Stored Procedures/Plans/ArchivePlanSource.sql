-- Preserves known operational records before default keep-history deletion, including older clients.
CREATE PROCEDURE [PlanningInternal].[ArchivePlanSource]@Kind CHAR(1),@Id INT
AS
BEGIN
 SET NOCOUNT ON;
 IF EXISTS(SELECT 1 FROM [Planning].[RetiredPlanSources]WHERE Kind=@Kind AND Id=@Id)RETURN;
   DECLARE @Archive NVARCHAR(MAX);
   IF @Kind='E'
    SELECT @Archive=(SELECT e.*,JSON_QUERY((SELECT i.* FROM [Planning].[PlannerEntryItems]i WHERE i.EntryId=e.Id FOR JSON PATH))Items,
      JSON_QUERY((SELECT p.* FROM [Planning].[PlannerEntryProgress]p WHERE p.EntryId=e.Id FOR JSON PATH))Progress,
      JSON_QUERY((SELECT o.* FROM [Planning].[EntryOutcomes]o WHERE o.EntryId=e.Id FOR JSON PATH))Outcomes
      FROM [Planning].[PlannerEntries]e WHERE e.Id=@Id FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);
   ELSE SELECT @Archive=(SELECT r.*,JSON_QUERY((SELECT c.* FROM [Planning].[PlanCompletions]c WHERE c.Kind='R' AND c.Id=r.Id FOR JSON PATH))Completions
     FROM [Planning].[Routines]r WHERE r.Id=@Id FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);
   IF @Archive IS NOT NULL INSERT [Planning].[RetiredPlanSources](Kind,Id,Content)VALUES(@Kind,@Id,@Archive);
END;
