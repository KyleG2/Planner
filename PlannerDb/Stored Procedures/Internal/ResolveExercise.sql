CREATE PROCEDURE [PlanningInternal].[ResolveExercise]
    @Name NVARCHAR(150), @Id INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    -- Call under the existing graph lock, preventing duplicate catalogue entries.
    SET @Name = LTRIM(RTRIM(@Name));
    IF @Name IS NULL OR LEN(@Name) = 0 THROW 51500, 'Enter an exercise name.', 1;
    SET @Id = NULL;
    SELECT @Id = [Id] FROM [Planning].[Exercises] WHERE [Name] = @Name;
    IF @Id IS NULL
    BEGIN
        INSERT INTO [Planning].[Exercises] ([Name]) VALUES (@Name);
        SET @Id = CONVERT(INT, SCOPE_IDENTITY());
    END;
END;
