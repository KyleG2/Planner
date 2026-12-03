/*
Purpose:
    Creates an independent routine and returns its new content Id in @Id.
Type handling:
    The stable @TypeCode is resolved to RoutineTypes.Id; callers do not depend on
    environment-specific numeric type Ids. New routines initially own no items.
*/
CREATE PROCEDURE [Planning].[CreateRoutine]
    @Name NVARCHAR(150),
    @TypeCode NVARCHAR(50),
    @Id INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TypeId INT;

    SELECT @TypeId = [Id]
    FROM [Planning].[RoutineTypes]
    WHERE [Code] = @TypeCode;

    IF @TypeId IS NULL
    BEGIN
        THROW 51100, 'The requested routine type was not found.', 1;
    END;

    INSERT INTO [Planning].[Routines]
    (
        [Name],
        [TypeId]
    )
    VALUES
    (
        @Name,
        @TypeId
    );

    SET @Id = CONVERT(INT, SCOPE_IDENTITY());
END;
