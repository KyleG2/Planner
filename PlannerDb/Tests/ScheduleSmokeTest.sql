/* Run against an isolated test database. All fixture changes roll back. */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
BEGIN TRANSACTION;
DECLARE @Today DATE = CONVERT(DATE, SYSDATETIMEOFFSET() AT TIME ZONE 'GMT Standard Time');
DECLARE @Holidays [Planning].[BankHolidayList];
INSERT INTO @Holidays VALUES
    (N'england-and-wales', @Today, N'Test bank holiday'),
    (N'scotland', DATEADD(DAY, 1, @Today), N'Test Scottish holiday'),
    (N'northern-ireland', DATEADD(DAY, 2, @Today), N'Test Northern Irish holiday');
DECLARE @Before BINARY(8) = (SELECT [Version] FROM [Planning].[PlannerSettings] WHERE [Id] = 1);
EXEC [Planning].[ReplaceBankHolidays] @Holidays;
IF @Before = (SELECT [Version] FROM [Planning].[PlannerSettings] WHERE [Id] = 1)
    THROW 51400, 'A changed holiday feed did not invalidate the schedule version.', 1;
SET @Before = (SELECT [Version] FROM [Planning].[PlannerSettings] WHERE [Id] = 1);
EXEC [Planning].[ReplaceBankHolidays] @Holidays;
IF @Before <> (SELECT [Version] FROM [Planning].[PlannerSettings] WHERE [Id] = 1)
    THROW 51400, 'An unchanged holiday refresh invalidated open selections.', 1;
IF NOT EXISTS (SELECT 1 FROM [Planning].[BankHolidaySync] WHERE [LastSuccessUtc] IS NOT NULL)
    THROW 51400, 'Holiday refresh timestamp missing.', 1;
IF NOT EXISTS (SELECT 1 FROM [Planning].[BankHolidays] WHERE [Region] = N'scotland' AND [Date] = DATEADD(DAY, 1, @Today))
    THROW 51400, 'Region-specific holidays were lost.', 1;

DECLARE @Dates [Planning].[CalendarDateChanges];
INSERT INTO @Dates VALUES (@Today, 1);
EXEC [Planning].[ApplyScheduleEdit] @Action=N'Days', @ExpectedVersion=@Before, @Dates=@Dates, @Kind='H';
SET @Before = (SELECT [Version] FROM [Planning].[PlannerSettings] WHERE [Id] = 1);
EXEC [Planning].[ApplyScheduleEdit] @Action=N'Settings', @ExpectedVersion=@Before, @Dates=@Dates,
    @BankHolidaysAreDaysOff=0, @BankHolidayRegion=N'scotland';
IF NOT EXISTS (SELECT 1 FROM [Planning].[CalendarDayOverrides] WHERE [Date]=@Today AND [ManualHoliday]=1)
    THROW 51400, 'Changing holiday settings erased a manual holiday.', 1;

DECLARE @RoutineId INT;
EXEC [Planning].[CreateRoutine] @Name=N'Schedule cascade test', @TypeCode=N'Regular', @Id=@RoutineId OUTPUT;
SET @Before = (SELECT [Version] FROM [Planning].[PlannerSettings] WHERE [Id] = 1);
EXEC [Planning].[ApplyScheduleEdit] @Action=N'Rule', @ExpectedVersion=@Before, @Dates=@Dates, @RoutineId=@RoutineId, @Kind='H';
SET @Before = (SELECT [Version] FROM [Planning].[PlannerSettings] WHERE [Id] = 1);
EXEC [Planning].[ApplyScheduleEdit] @Action=N'RoutineDates', @ExpectedVersion=@Before, @Dates=@Dates, @RoutineId=@RoutineId;
SET @Before = (SELECT [Version] FROM [Planning].[PlannerSettings] WHERE [Id] = 1);
EXEC [Planning].[DeleteRoutine] @Id=@RoutineId;
IF EXISTS (SELECT 1 FROM [Planning].[RoutineSchedules] WHERE [RoutineId]=@RoutineId)
    OR EXISTS (SELECT 1 FROM [Planning].[RoutineDateOverrides] WHERE [RoutineId]=@RoutineId)
    THROW 51400, 'Deleting a routine did not cascade to its schedule.', 1;
IF @Before = (SELECT [Version] FROM [Planning].[PlannerSettings] WHERE [Id] = 1)
    THROW 51400, 'Deleting a scheduled routine did not invalidate the schedule version.', 1;
SET @Before = (SELECT [Version] FROM [Planning].[PlannerSettings] WHERE [Id] = 1);
CREATE USER [ScheduleSmokeApplication] WITHOUT LOGIN;
ALTER ROLE [PlannerApplication] ADD MEMBER [ScheduleSmokeApplication];
EXECUTE AS USER = N'ScheduleSmokeApplication';
IF HAS_PERMS_BY_NAME(N'Planning.PlannerSettings', N'OBJECT', N'SELECT') <> 0
    THROW 51400, 'The application role can directly read the settings table.', 1;
DECLARE @ApplicationDates [Planning].[CalendarDateChanges];
EXEC [Planning].[ApplyScheduleEdit] @Action=N'WorkWeek', @ExpectedVersion=@Before, @Dates=@ApplicationDates, @WeekdayMask=15;
EXEC [Planning].[GetScheduleData] @Start=@Today, @End=@Today;
REVERT;
ROLLBACK TRANSACTION;
PRINT N'Passed bank-holiday cache, settings preservation, schedule cascade and restricted-role checks (all fixtures rolled back).';
