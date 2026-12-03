/*
Purpose:
    Filters and pages routine summaries without loading the complete routine list
    into the application. Name matching is partial and type matching is exact.
Filtering:
    Blank filters are treated as absent. The database's case-insensitive collation
    makes both comparisons case-insensitive.
*/
CREATE PROCEDURE [Planning].[SearchRoutines]
    @Name NVARCHAR(150) = NULL,
    @TypeCode NVARCHAR(50) = NULL,
    @PageNumber INT = 1,
    @PageSize INT = 10,
    @TotalCount INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;

    IF @PageNumber < 1 OR @PageSize < 1 OR @PageSize > 100
    BEGIN;
        THROW 51117, 'The requested routine search page is invalid.', 1;
    END;

    SET @Name = NULLIF(LTRIM(RTRIM(@Name)), N'');
    SET @TypeCode = NULLIF(LTRIM(RTRIM(@TypeCode)), N'');

    -- Select the count of everything from routines where the name partially matches and the type code matches
    SELECT @TotalCount = COUNT(*)
    FROM [Planning].[Routines] AS [r]
    INNER JOIN [Planning].[RoutineTypes] AS [rt]
        ON [rt].[Id] = [r].[TypeId]
    WHERE
        (@Name IS NULL OR CHARINDEX(@Name, [r].[Name]) > 0)
        AND (@TypeCode IS NULL OR [rt].[Code] = @TypeCode);

    DECLARE @OffsetRows BIGINT =
        (CONVERT(BIGINT, @PageNumber) - 1) * @PageSize;

    -- Select a paginated set of routines where the name partially matches and the type code matches
    SELECT
        [r].[Id],
        [r].[Name],
        [r].[CreatedOn],
        [r].[ModifiedOn],
        [r].[TypeId],
        [rt].[Code] AS [TypeCode]
    FROM [Planning].[Routines] AS [r]
    INNER JOIN [Planning].[RoutineTypes] AS [rt]
        ON [rt].[Id] = [r].[TypeId]
    WHERE
        (@Name IS NULL OR CHARINDEX(@Name, [r].[Name]) > 0)
        AND (@TypeCode IS NULL OR [rt].[Code] = @TypeCode)
    ORDER BY
        [r].[CreatedOn] DESC,
        [r].[Id] DESC
    OFFSET @OffsetRows ROWS
    FETCH NEXT @PageSize ROWS ONLY;
END;
