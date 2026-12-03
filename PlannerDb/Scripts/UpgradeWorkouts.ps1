param([string]$Server='(localdb)\MSSQLLocalDB', [string]$Database='PlannerDb')
# Run before publishing this SQL project over an older database. Exercise text
# is migrated to catalogue IDs in the same transaction as replacing procedures.
$ErrorActionPreference='Stop'
$projectDirectory=Split-Path $PSScriptRoot -Parent
$script=@'
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
SET LOCK_TIMEOUT 30000;
BEGIN TRANSACTION;
IF COL_LENGTH(N'Planning.Routines', N'Version') IS NULL
    ALTER TABLE [Planning].[Routines] ADD [Version] ROWVERSION NOT NULL;
GO
'@
foreach ($name in @('Exercises','Workouts','WorkoutItems','WorkoutSets')) {
    $definition=Get-Content -LiteralPath (Join-Path $projectDirectory "Tables/$name.sql") -Raw
    $script+="`nIF OBJECT_ID(N'Planning.$name',N'U') IS NULL BEGIN`n$definition`nEND;`nGO`n"
}
$script+=@'
IF COL_LENGTH(N'Planning.GymRoutineItems',N'ExerciseId') IS NULL
    ALTER TABLE [Planning].[GymRoutineItems] ADD [ExerciseId] INT NULL;
GO
IF COL_LENGTH(N'Planning.GymRoutineItems',N'Exercise') IS NOT NULL
BEGIN
    EXEC(N'INSERT INTO [Planning].[Exercises] ([Name])
        SELECT DISTINCT LTRIM(RTRIM([g].[Exercise])) COLLATE Latin1_General_100_CI_AS FROM [Planning].[GymRoutineItems] [g]
        WHERE NOT EXISTS(SELECT 1 FROM [Planning].[Exercises] [e] WHERE [e].[Name]=LTRIM(RTRIM([g].[Exercise])) COLLATE Latin1_General_100_CI_AS);
        UPDATE [g] SET [ExerciseId]=[e].[Id] FROM [Planning].[GymRoutineItems] [g]
        JOIN [Planning].[Exercises] [e] ON [e].[Name]=LTRIM(RTRIM([g].[Exercise])) COLLATE Latin1_General_100_CI_AS;');
    IF OBJECT_ID(N'Planning.CK_GymRoutineItems_Exercise_NotBlank',N'C') IS NOT NULL
        ALTER TABLE [Planning].[GymRoutineItems] DROP CONSTRAINT [CK_GymRoutineItems_Exercise_NotBlank];
    ALTER TABLE [Planning].[GymRoutineItems] DROP COLUMN [Exercise];
END;
GO
ALTER TABLE [Planning].[GymRoutineItems] ALTER COLUMN [ExerciseId] INT NOT NULL;
IF OBJECT_ID(N'Planning.FK_GymRoutineItems_Exercise',N'F') IS NULL
    ALTER TABLE [Planning].[GymRoutineItems] ADD CONSTRAINT [FK_GymRoutineItems_Exercise]
        FOREIGN KEY ([ExerciseId]) REFERENCES [Planning].[Exercises]([Id]);
GO
'@
foreach ($name in @('WorkoutItemList','WorkoutSetList','IdList')) {
    $definition=(Get-Content -LiteralPath (Join-Path $projectDirectory "Types/$name.sql") -Raw).Replace("'","''")
    $script+="`nIF TYPE_ID(N'Planning.$name') IS NULL EXEC(N'$definition');`nGO`n"
}
foreach ($path in @(
    'Stored Procedures/Internal/ResolveExercise.sql','Stored Procedures/Internal/TrimWorkout.sql',
    'Stored Procedures/Workouts/CreateExercise.sql','Stored Procedures/Workouts/CreateWorkout.sql',
    'Stored Procedures/Workouts/GetWorkout.sql','Stored Procedures/Workouts/SaveWorkout.sql','Stored Procedures/Workouts/DeleteWorkout.sql',
    'Stored Procedures/Workouts/GetWorkoutOptions.sql','Stored Procedures/Workouts/SearchWorkouts.sql','Stored Procedures/Workouts/GetWorkoutHistory.sql',
    'Stored Procedures/GymRoutineItems/CreateGymRoutineItem.sql','Stored Procedures/GymRoutineItems/UpdateGymRoutineItem.sql',
    'Stored Procedures/Routines/GetRoutineById.sql','Stored Procedures/Routines/ApplyRoutineEdit.sql'
)) {
    $definition=Get-Content -LiteralPath (Join-Path $projectDirectory $path) -Raw
    $script+="`n"+($definition -replace 'CREATE PROCEDURE','CREATE OR ALTER PROCEDURE')+"`nGO`n"
}
foreach ($entry in @(@('IX_Workouts_CreatedOnUtc','Workouts'),@('IX_WorkoutItems_Exercise','WorkoutItems'))) {
    $definition=Get-Content -LiteralPath (Join-Path $projectDirectory "Indexes/$($entry[0]).sql") -Raw
    $script+="`nIF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'$($entry[0])' AND object_id=OBJECT_ID(N'Planning.$($entry[1])'))`n$definition`nGO`n"
}
$permissions=Get-Content -LiteralPath (Join-Path $projectDirectory 'Security/Permissions/PlannerApplication.sql') -Raw
# Older installs may not have schedule types yet. Grant each type when present.
$permissions=[regex]::Replace($permissions, 'GRANT REFERENCES ON TYPE::\[Planning\]\.\[(\w+)\] TO \[PlannerApplication\];', { param($match) "IF TYPE_ID(N'Planning.$($match.Groups[1].Value)') IS NOT NULL EXEC(N'$($match.Value)');" })
$script+="`n"+$permissions+"`nGO`nCOMMIT TRANSACTION;`nGO`n"
$temporaryScript=Join-Path ([IO.Path]::GetTempPath()) ('planner-workouts-upgrade-'+[guid]::NewGuid().ToString('N')+'.sql')
try {
    Set-Content -LiteralPath $temporaryScript -Value $script -Encoding utf8
    & sqlcmd -S $Server -d $Database -E -b -i $temporaryScript
    if ($LASTEXITCODE -ne 0) { throw 'Workout upgrade failed; the transaction was rolled back.' }
} finally { Remove-Item -LiteralPath $temporaryScript -ErrorAction SilentlyContinue }
