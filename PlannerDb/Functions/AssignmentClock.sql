-- Read a precomputed clock boundary. The caller gives date overrides priority.
CREATE FUNCTION PlanningInternal.AssignmentClock(@Options NVARCHAR(MAX), @Date DATE, @Default TIME(0))
RETURNS TIME(0)
AS
BEGIN
 IF @Options IS NULL OR JSON_QUERY(@Options,'$.clockSteps') IS NULL RETURN @Default;
 DECLARE @Clock TIME(0);
 SELECT TOP(1) @Clock=[time] FROM OPENJSON(@Options,'$.clockSteps')
 WITH ([from] DATE,[time] TIME(0)) WHERE [from]<=@Date ORDER BY [from] DESC;
 RETURN COALESCE(@Clock,@Default);
END;
