/*
Purpose:
    Idempotently seeds the built-in routine types after deployment.
Notes:
    Numeric type Ids are intentionally not fixed. Procedures look types up by
    their stable Code, and repeated deployments do not insert duplicates.
*/
IF NOT EXISTS
(
    SELECT 1
    FROM [Planning].[RoutineTypes]
    WHERE [Code] = N'Regular'
)
BEGIN
    INSERT INTO [Planning].[RoutineTypes] ([Code])
    VALUES (N'Regular');
END;

IF NOT EXISTS
(
    SELECT 1
    FROM [Planning].[RoutineTypes]
    WHERE [Code] = N'Gym'
)
BEGIN
    INSERT INTO [Planning].[RoutineTypes] ([Code])
    VALUES (N'Gym');
END;
