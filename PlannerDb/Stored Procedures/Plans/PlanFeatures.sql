-- Atomic owner-scoped history, date-link, retirement and appointment-transfer operations.
CREATE PROCEDURE [Planning].[PlanFeatures] @Action NVARCHAR(30),@Payload NVARCHAR(MAX)
AS
BEGIN
 SET NOCOUNT ON;SET XACT_ABORT ON;
 IF SESSION_CONTEXT(N'PlannerOwnerId') IS NULL THROW 51603,'Sign in to access planning records.',1;
 IF ISJSON(@Payload)<>1 THROW 51600,'Invalid planning request.',1;
 DECLARE @Date DATE=TRY_CONVERT(DATE,JSON_VALUE(@Payload,'$.date')),@Id INT=TRY_CONVERT(INT,JSON_VALUE(@Payload,'$.id')),
 @Today DATE=CONVERT(DATE,SYSDATETIMEOFFSET() AT TIME ZONE 'GMT Standard Time'),
 @Version BINARY(8)=TRY_CONVERT(BINARY(8),JSON_VALUE(@Payload,'$.version'),1),@Result INT;
 BEGIN TRY
 BEGIN TRANSACTION;EXEC [PlanningInternal].[AcquireGraphMutationLock];
 IF @Action IN ('ReadAssignment','SaveAssignment','RenameSource')
 BEGIN
  DECLARE @SourceKind CHAR(1)=JSON_VALUE(@Payload,'$.kind'), @Actual BINARY(8), @ResultJson NVARCHAR(MAX);
  IF @SourceKind='R' SELECT @Actual=Version FROM Planning.Routines WHERE Id=@Id;
  IF @SourceKind='E' SELECT @Actual=Version FROM Planning.PlannerEntries WHERE Id=@Id AND (@Action<>'RenameSource' OR [Type]<>'A');
  IF @Actual IS NULL THROW 51603,'The planning item is unavailable.',1;
  IF @Action<>'ReadAssignment' AND (@Version IS NULL OR @Actual<>@Version) THROW 51601,'This item changed. Review the saved version.',1;
  IF @Action='RenameSource'
  BEGIN
   IF EXISTS(SELECT 1 FROM Planning.EditorDrafts WHERE Kind=@SourceKind AND SourceId=@Id AND State='Open')
    THROW 51601,'Resume or discard the open editing draft before renaming this item.',1;
   DECLARE @Name NVARCHAR(4000)=TRIM(JSON_VALUE(@Payload,'$.title'));
   IF @Name IS NULL OR LEN(@Name) NOT BETWEEN 1 AND 150 THROW 51600,'Enter a valid title.',1;
   IF @SourceKind='R' UPDATE Planning.Routines SET Name=@Name,ModifiedOn=SYSUTCDATETIME() WHERE Id=@Id;
   ELSE BEGIN
    IF EXISTS(SELECT 1 FROM Planning.PlannerEntries WHERE Id=@Id AND Type IN ('S','O') AND CompletedAtUtc IS NOT NULL) THROW 51602,'This item is complete.',1;
    UPDATE Planning.PlannerEntries SET Title=@Name,ModifiedOnUtc=SYSUTCDATETIME() WHERE Id=@Id;
   END;
   SET @ResultJson=N'{"saved":true}';
  END
  ELSE IF @Action='ReadAssignment' EXEC PlanningInternal.ReadAssignment @SourceKind,@Id,@ResultJson OUTPUT;
  ELSE BEGIN
   DECLARE @Assignment NVARCHAR(MAX)=JSON_QUERY(@Payload,'$.schedule'),@ExpectedCalendar BINARY(8)=TRY_CONVERT(BINARY(8),JSON_VALUE(@Payload,'$.calendarVersion'),1);
   EXEC PlanningInternal.SaveAssignment @SourceKind,@Id,@ExpectedCalendar,@Assignment;
   DECLARE @Next DATE;
   IF @SourceKind='E' AND EXISTS(SELECT 1 FROM Planning.PlannerEntries WHERE Id=@Id AND IsScheduled=1)
   BEGIN
    DECLARE @Only DATE=TRY_CONVERT(DATE,JSON_VALUE(@Assignment,'$.onlyOccurrence')),
     @From DATE=COALESCE(TRY_CONVERT(DATE,JSON_VALUE(@Assignment,'$.effectiveFrom')),@Today),
     @Through DATE=(SELECT CompletedThroughDate FROM Planning.PlannerEntries WHERE Id=@Id);
    IF @Only IS NOT NULL AND PlanningInternal.EntryOccursOn(@Id,@Only)=1 SET @Next=@Only;
    ELSE SELECT TOP(1) @Next=d.[Date]
     FROM GENERATE_SERIES(0,DATEDIFF(DAY,@From,EOMONTH(DATEADD(MONTH,24,@Today)))) n
     CROSS APPLY (SELECT DATEADD(DAY,n.value,@From) [Date]) d
     WHERE (@Through IS NULL OR d.[Date]>@Through) AND PlanningInternal.EntryOccursOn(@Id,d.[Date])=1 ORDER BY n.value;
   END;
   SET @ResultJson=(SELECT CAST(1 AS BIT) saved,@Next [date] FOR JSON PATH,WITHOUT_ARRAY_WRAPPER,INCLUDE_NULL_VALUES);
  END;
  SELECT @ResultJson;COMMIT;RETURN;
 END;
 IF @Action='History'
 BEGIN
  SELECT COALESCE((SELECT Content FROM [Planning].[DailyPlanHistory] WHERE [Date]=@Date),N'null');COMMIT;RETURN;
 END;
 IF @Action='HistoryRange'
 BEGIN
  SELECT COALESCE((SELECT [Date] [date],JSON_QUERY(Content) [content] FROM [Planning].[DailyPlanHistory]
    WHERE [Date]>=TRY_CONVERT(DATE,JSON_VALUE(@Payload,'$.start')) AND [Date]<=TRY_CONVERT(DATE,JSON_VALUE(@Payload,'$.end')) FOR JSON PATH),N'[]');COMMIT;RETURN;
 END;
 IF @Action='TransferResult'
 BEGIN
  DECLARE @Retry UNIQUEIDENTIFIER=TRY_CONVERT(UNIQUEIDENTIFIER,JSON_VALUE(@Payload,'$.token'));
  IF EXISTS(SELECT 1 FROM [Planning].[AppointmentTransfers]WHERE Token=@Retry AND (SourceId<>@Id OR JSON_QUERY(Request,'$.request')<>JSON_QUERY(@Payload,'$.request')))
   THROW 51601,'This transfer token belongs to another request.',1;
  SELECT COALESCE((SELECT CONCAT(N'{"id":',ResultId,N'}')FROM [Planning].[AppointmentTransfers]WHERE Token=@Retry AND SourceId=@Id),N'null');COMMIT;RETURN;
 END;
 IF @Action='Capture'
 BEGIN
  IF @Date<>@Today THROW 51601,'The planning day changed during capture; retry on the current day.',1;
  DECLARE @Content NVARCHAR(MAX)=JSON_QUERY(@Payload,'$.content');
  IF @Content IS NULL THROW 51600,'Missing daily snapshot.',1;
  IF EXISTS(SELECT 1 FROM [Planning].[DailyPlanHistory] WHERE [Date]=@Date)
   UPDATE [Planning].[DailyPlanHistory] SET Content=@Content,CapturedAtUtc=SYSUTCDATETIME() WHERE [Date]=@Date;
  ELSE INSERT [Planning].[DailyPlanHistory]([Date],Content)VALUES(@Date,@Content);
 END
 ELSE IF @Action='ListDate'
 BEGIN
  IF NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntries]WHERE Id=@Id AND [Type]='P' AND Version=@Version)
   THROW 51601,'The permanent list changed. Reload before scheduling it.',1;
  IF @Date IS NULL OR @Date<@Today OR @Date>EOMONTH(DATEADD(MONTH,24,@Today))THROW 51600,'Choose today or a future date within the calendar limit.',1;
  DECLARE @Time TIME(0)=TRY_CONVERT(TIME(0),JSON_VALUE(@Payload,'$.time'));
  IF JSON_VALUE(@Payload,'$.time') IS NOT NULL AND @Time IS NULL THROW 51600,'Choose a valid time.',1;
  DELETE [Planning].[PermanentListDates]WHERE EntryId=@Id AND [Date]=@Date;
  IF COALESCE(JSON_VALUE(@Payload,'$.remove'),'false')<>'true'
   INSERT [Planning].[PermanentListDates](EntryId,[Date],[Time])VALUES(@Id,@Date,@Time);
  UPDATE [Planning].[PlannerEntries]SET ModifiedOnUtc=SYSUTCDATETIME()WHERE Id=@Id;
 END
 ELSE IF @Action='Retire'
 BEGIN
  DECLARE @Kind CHAR(1)=JSON_VALUE(@Payload,'$.kind');
  IF @Kind IS NULL OR @Kind NOT IN('R','E') THROW 51600,'Choose a routine or entry.',1;
  DECLARE @RetireDraftId UNIQUEIDENTIFIER=TRY_CONVERT(UNIQUEIDENTIFIER,JSON_VALUE(@Payload,'$.draftId')),
          @RetireDraftVersion BINARY(8)=TRY_CONVERT(BINARY(8),JSON_VALUE(@Payload,'$.draftVersion'),1);
  IF @RetireDraftId IS NOT NULL
  BEGIN
   -- A successful removal from Edit mode closes the same draft in this transaction.
   UPDATE [Planning].[EditorDrafts] SET [State]='Discarded',UpdatedOnUtc=SYSUTCDATETIME()
   WHERE Id=@RetireDraftId AND Kind=@Kind AND SourceId=@Id AND [State]='Open' AND Version=@RetireDraftVersion;
   IF @@ROWCOUNT<>1 THROW 51601,'This draft changed. Reload it before removing the item.',1;
  END;
  IF COALESCE(JSON_VALUE(@Payload,'$.removeHistory'),'false')<>'true'
  BEGIN
   EXEC [PlanningInternal].[ArchivePlanSource]@Kind,@Id;
  END;
  IF @Kind='R'
  BEGIN
   IF NOT EXISTS(SELECT 1 FROM [Planning].[Routines]WHERE Id=@Id AND Version=@Version)THROW 51601,'The routine changed. Reload before deleting it.',1;
   EXEC [Planning].[DeleteRoutine]@Id=@Id;
  END
  ELSE IF @Kind='E'
  BEGIN
   DECLARE @Calendar BINARY(8)=TRY_CONVERT(BINARY(8),JSON_VALUE(@Payload,'$.calendarVersion'),1);
   IF NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntries]WHERE Id=@Id AND Version=@Version) OR
      @Calendar IS NULL OR @Calendar<>(SELECT Version FROM [Planning].[PlannerSettings]WHERE Id=1)
    THROW 51601,'The entry or calendar changed. Reload before deleting it.',1;
   DELETE [Planning].[PlanTimings]WHERE Kind='E' AND Id=@Id;
   DELETE [Planning].[PlanCompletions]WHERE Kind='E' AND Id=@Id;
   DELETE [Planning].[PermanentListDates]WHERE EntryId=@Id;
   DELETE [Planning].[PlannerEntries]WHERE Id=@Id;
  END
  ELSE THROW 51600,'Choose a routine or entry.',1;
  IF JSON_VALUE(@Payload,'$.removeHistory')='true'
  BEGIN
   DELETE [Planning].[PlanHistoryProgress]WHERE Kind=@Kind AND Id=@Id;
   DELETE [Planning].[RetiredPlanSources]WHERE Kind=@Kind AND Id=@Id;
   UPDATE h SET Content=JSON_MODIFY(h.Content,'$.items',JSON_QUERY(COALESCE(x.Items,N'[]')))
   FROM [Planning].[DailyPlanHistory]h
   CROSS APPLY(SELECT N'['+STRING_AGG(CONVERT(NVARCHAR(MAX),j.value),N',')WITHIN GROUP(ORDER BY TRY_CONVERT(INT,j.[key]))+N']' Items
    FROM OPENJSON(h.Content,'$.items')j
    WHERE NOT(JSON_VALUE(j.value,'$.kind')=@Kind AND TRY_CONVERT(INT,JSON_VALUE(j.value,'$.id'))=@Id)
     AND NOT(@Kind='R' AND TRY_CONVERT(INT,COALESCE(JSON_VALUE(j.value,'$.sourceRoutineId'),N'0'))=@Id)
     AND NOT(@Kind='R' AND JSON_VALUE(j.value,'$.type')='Workout' AND TRY_CONVERT(INT,JSON_VALUE(j.value,'$.itemId'))=@Id))x;
   UPDATE h SET Content=JSON_MODIFY(h.Content,'$.calendar.routines',JSON_QUERY(COALESCE(x.Items,N'[]')))
   FROM [Planning].[DailyPlanHistory]h
   CROSS APPLY(SELECT N'['+STRING_AGG(CONVERT(NVARCHAR(MAX),j.value),N',')WITHIN GROUP(ORDER BY TRY_CONVERT(INT,j.[key]))+N']'Items
    FROM OPENJSON(h.Content,'$.calendar.routines')j WHERE @Kind<>'R' OR TRY_CONVERT(INT,JSON_VALUE(j.value,'$.id'))<>@Id)x
   WHERE JSON_QUERY(h.Content,'$.calendar')IS NOT NULL;
   UPDATE h SET Content=JSON_MODIFY(h.Content,'$.calendar.entries',JSON_QUERY(COALESCE(x.Items,N'[]')))
   FROM [Planning].[DailyPlanHistory]h
   CROSS APPLY(SELECT N'['+STRING_AGG(CONVERT(NVARCHAR(MAX),j.value),N',')WITHIN GROUP(ORDER BY TRY_CONVERT(INT,j.[key]))+N']'Items
    FROM OPENJSON(h.Content,'$.calendar.entries')j WHERE @Kind<>'E' OR TRY_CONVERT(INT,JSON_VALUE(j.value,'$.id'))<>@Id)x
   WHERE JSON_QUERY(h.Content,'$.calendar')IS NOT NULL;
  END;
 END
 ELSE IF @Action='Transfer'
 BEGIN
  DECLARE @Token UNIQUEIDENTIFIER=TRY_CONVERT(UNIQUEIDENTIFIER,JSON_VALUE(@Payload,'$.token'));
  IF @Token IS NULL OR @Token='00000000-0000-0000-0000-000000000000'THROW 51600,'A transfer token is required.',1;
  SELECT @Result=ResultId FROM [Planning].[AppointmentTransfers]WHERE Token=@Token AND SourceId=@Id AND Request=@Payload;
  IF @Result IS NOT NULL BEGIN SELECT CONCAT(N'{"id":',@Result,N'}');COMMIT;RETURN;END;
  IF EXISTS(SELECT 1 FROM [Planning].[AppointmentTransfers]WHERE Token=@Token)THROW 51601,'This transfer token was already used for another request.',1;
  DECLARE @Recurring BIT,@SourceDate DATE=TRY_CONVERT(DATE,JSON_VALUE(@Payload,'$.sourceDate')),@Mode NVARCHAR(10)=JSON_VALUE(@Payload,'$.mode');
  SELECT @Recurring=IsRecurring FROM [Planning].[PlannerEntries]WHERE Id=@Id AND [Type]='A' AND Version=@Version;
  IF @Recurring IS NULL THROW 51601,'The appointment changed. Reload before moving or copying it.',1;
  IF @Mode NOT IN('Move','Copy') OR @Date IS NULL OR @Date<@Today OR @Date>EOMONTH(DATEADD(MONTH,24,@Today))THROW 51600,'Choose Move or Copy and a valid destination.',1;
  IF @Mode='Move' AND @SourceDate<@Today THROW 51600,'Past appearances are historical records. Copy this appointment instead.',1;
  IF @SourceDate IS NULL OR [PlanningInternal].[EntryOccursOn](@Id,@SourceDate)=0 THROW 51601,'The original occurrence is unavailable.',1;
  DECLARE @Definition NVARCHAR(MAX)=JSON_QUERY(@Payload,'$.definition'),@CV BINARY(8)=TRY_CONVERT(BINARY(8),JSON_VALUE(@Payload,'$.calendarVersion'),1);
  -- Keep a rescheduled occurrence attached to its series and reminders where the target is free.
  IF @Mode='Move' AND @Recurring=1 AND (@Date=@SourceDate OR PlanningInternal.EntryOccursOn(@Id,@Date)=0)
  BEGIN
   IF @CV IS NULL OR NOT EXISTS(SELECT 1 FROM Planning.PlannerSettings WHERE Id=1 AND Version=@CV)
    THROW 51601,'Calendar settings changed. Reload before saving.',1;
   IF EXISTS(SELECT 1 FROM Planning.EntryOutcomes WHERE EntryId=@Id AND [Date] IN (@Date,@SourceDate))
    THROW 51602,'Recorded appointments retain their dates.',1;
   SET @Result=@Id;
   DELETE Planning.PlannerEntryDates WHERE EntryId=@Id AND [Date] IN (@Date,@SourceDate);
   IF @Date<>@SourceDate INSERT Planning.PlannerEntryDates(EntryId,[Date],IsIncluded) VALUES(@Id,@SourceDate,0);
   INSERT Planning.PlannerEntryDates(EntryId,[Date],IsIncluded,OverrideTime,[Time],EndTime)
    VALUES(@Id,@Date,1,1,JSON_VALUE(@Definition,'$.time'),JSON_VALUE(@Definition,'$.endTime'));
   UPDATE Planning.PlannerEntries SET ModifiedOnUtc=SYSUTCDATETIME() WHERE Id=@Id;
  END
  ELSE IF @Mode='Move' AND @Recurring=0
  BEGIN
   SET @Result=@Id;
   EXEC [Planning].[SavePlannerEntry]@Id=@Result OUTPUT,@CreationToken=@Token,@ExpectedVersion=@Version,@CalendarVersion=@CV,@Definition=@Definition;
  END
  ELSE
  BEGIN
   EXEC [Planning].[SavePlannerEntry]@Id=@Result OUTPUT,@CreationToken=@Token,@ExpectedVersion=NULL,@CalendarVersion=@CV,@Definition=@Definition;
   IF @Mode='Move'EXEC [Planning].[ApplyPlannerEntryAction]@Id=@Id,@ExpectedVersion=@Version,@CalendarVersion=@CV,@Action=N'HideOccurrence',@Date=@SourceDate;
  END;
  INSERT [Planning].[AppointmentTransfers](Token,SourceId,ResultId,Request)VALUES(@Token,@Id,@Result,@Payload);
  SELECT CONCAT(N'{"id":',@Result,N'}');COMMIT;RETURN;
 END
 ELSE THROW 51600,'Choose a supported planning command.',1;
 SELECT N'{"saved":true}';COMMIT;
 END TRY
 BEGIN CATCH IF XACT_STATE()<>0 ROLLBACK;THROW;END CATCH;
END;
