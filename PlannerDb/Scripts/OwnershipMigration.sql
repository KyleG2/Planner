SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO
IF COL_LENGTH(N'Planning.CalendarDayOverrides',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[CalendarDayOverrides] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_CalendarDayOverrides_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[CalendarDayOverrides] DROP CONSTRAINT [DF_CalendarDayOverrides_LegacyOwner];
ALTER TABLE [Planning].[CalendarDayOverrides] ADD CONSTRAINT [DF_CalendarDayOverrides_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=OBJECT_ID(N'Planning.CalendarDayOverrides') AND ic.index_id=1 AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[CalendarDayOverrides] DROP CONSTRAINT [PK_CalendarDayOverrides];
ALTER TABLE [Planning].[CalendarDayOverrides] ADD CONSTRAINT [PK_CalendarDayOverrides] PRIMARY KEY ([OwnerId],[Date]);
END;
GO
IF COL_LENGTH(N'Planning.ContainerItems',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[ContainerItems] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_ContainerItems_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[ContainerItems] DROP CONSTRAINT [DF_ContainerItems_LegacyOwner];
ALTER TABLE [Planning].[ContainerItems] ADD CONSTRAINT [DF_ContainerItems_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF COL_LENGTH(N'Planning.Containers',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[Containers] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_Containers_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[Containers] DROP CONSTRAINT [DF_Containers_LegacyOwner];
ALTER TABLE [Planning].[Containers] ADD CONSTRAINT [DF_Containers_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF OBJECT_ID(N'Planning.UQ_Containers_Owner_1') IS NULL ALTER TABLE [Planning].[Containers] ADD CONSTRAINT [UQ_Containers_Owner_1] UNIQUE ([OwnerId],[Id]);
GO
IF COL_LENGTH(N'Planning.Exercises',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[Exercises] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_Exercises_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[Exercises] DROP CONSTRAINT [DF_Exercises_LegacyOwner];
ALTER TABLE [Planning].[Exercises] ADD CONSTRAINT [DF_Exercises_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE i.object_id=OBJECT_ID(N'Planning.Exercises') AND i.name=N'UQ_Exercises_Name' AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[Exercises] DROP CONSTRAINT [UQ_Exercises_Name];
ALTER TABLE [Planning].[Exercises] ADD CONSTRAINT [UQ_Exercises_Name] UNIQUE ([OwnerId],[Name]);
END;
GO
IF OBJECT_ID(N'Planning.UQ_Exercises_Owner_1') IS NULL ALTER TABLE [Planning].[Exercises] ADD CONSTRAINT [UQ_Exercises_Owner_1] UNIQUE ([OwnerId],[Id]);
GO
IF COL_LENGTH(N'Planning.GymRoutineItems',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[GymRoutineItems] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_GymRoutineItems_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[GymRoutineItems] DROP CONSTRAINT [DF_GymRoutineItems_LegacyOwner];
ALTER TABLE [Planning].[GymRoutineItems] ADD CONSTRAINT [DF_GymRoutineItems_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF COL_LENGTH(N'Planning.PlannerEntries',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[PlannerEntries] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_PlannerEntries_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[PlannerEntries] DROP CONSTRAINT [DF_PlannerEntries_LegacyOwner];
ALTER TABLE [Planning].[PlannerEntries] ADD CONSTRAINT [DF_PlannerEntries_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE i.object_id=OBJECT_ID(N'Planning.PlannerEntries') AND i.name=N'UQ_PlannerEntries_Token' AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[PlannerEntries] DROP CONSTRAINT [UQ_PlannerEntries_Token];
ALTER TABLE [Planning].[PlannerEntries] ADD CONSTRAINT [UQ_PlannerEntries_Token] UNIQUE ([OwnerId],[CreationToken]);
END;
GO
IF OBJECT_ID(N'Planning.UQ_PlannerEntries_Owner_1') IS NULL ALTER TABLE [Planning].[PlannerEntries] ADD CONSTRAINT [UQ_PlannerEntries_Owner_1] UNIQUE ([OwnerId],[Id]);
GO
IF COL_LENGTH(N'Planning.PlannerEntryDates',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[PlannerEntryDates] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_PlannerEntryDates_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[PlannerEntryDates] DROP CONSTRAINT [DF_PlannerEntryDates_LegacyOwner];
ALTER TABLE [Planning].[PlannerEntryDates] ADD CONSTRAINT [DF_PlannerEntryDates_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF COL_LENGTH(N'Planning.PlannerEntryItems',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[PlannerEntryItems] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_PlannerEntryItems_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[PlannerEntryItems] DROP CONSTRAINT [DF_PlannerEntryItems_LegacyOwner];
ALTER TABLE [Planning].[PlannerEntryItems] ADD CONSTRAINT [DF_PlannerEntryItems_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF OBJECT_ID(N'Planning.UQ_PlannerEntryItems_Owner_1') IS NULL ALTER TABLE [Planning].[PlannerEntryItems] ADD CONSTRAINT [UQ_PlannerEntryItems_Owner_1] UNIQUE ([OwnerId],[EntryId],[Id]);
GO
IF COL_LENGTH(N'Planning.PlannerEntryProgress',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[PlannerEntryProgress] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_PlannerEntryProgress_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[PlannerEntryProgress] DROP CONSTRAINT [DF_PlannerEntryProgress_LegacyOwner];
ALTER TABLE [Planning].[PlannerEntryProgress] ADD CONSTRAINT [DF_PlannerEntryProgress_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF COL_LENGTH(N'Planning.PlannerEntryTimes',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[PlannerEntryTimes] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_PlannerEntryTimes_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[PlannerEntryTimes] DROP CONSTRAINT [DF_PlannerEntryTimes_LegacyOwner];
ALTER TABLE [Planning].[PlannerEntryTimes] ADD CONSTRAINT [DF_PlannerEntryTimes_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF COL_LENGTH(N'Planning.PlannerSettings',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[PlannerSettings] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_PlannerSettings_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[PlannerSettings] DROP CONSTRAINT [DF_PlannerSettings_LegacyOwner];
ALTER TABLE [Planning].[PlannerSettings] ADD CONSTRAINT [DF_PlannerSettings_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE ic.object_id=OBJECT_ID(N'Planning.PlannerSettings') AND ic.index_id=1 AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[PlannerSettings] DROP CONSTRAINT [PK_PlannerSettings];
ALTER TABLE [Planning].[PlannerSettings] ADD CONSTRAINT [PK_PlannerSettings] PRIMARY KEY ([OwnerId],[Id]);
END;
GO
IF COL_LENGTH(N'Planning.RoutineDateOverrides',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[RoutineDateOverrides] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_RoutineDateOverrides_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[RoutineDateOverrides] DROP CONSTRAINT [DF_RoutineDateOverrides_LegacyOwner];
ALTER TABLE [Planning].[RoutineDateOverrides] ADD CONSTRAINT [DF_RoutineDateOverrides_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF COL_LENGTH(N'Planning.RoutineItems',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[RoutineItems] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_RoutineItems_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[RoutineItems] DROP CONSTRAINT [DF_RoutineItems_LegacyOwner];
ALTER TABLE [Planning].[RoutineItems] ADD CONSTRAINT [DF_RoutineItems_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF COL_LENGTH(N'Planning.Routines',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[Routines] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_Routines_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[Routines] DROP CONSTRAINT [DF_Routines_LegacyOwner];
ALTER TABLE [Planning].[Routines] ADD CONSTRAINT [DF_Routines_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF OBJECT_ID(N'Planning.UQ_Routines_Owner_1') IS NULL ALTER TABLE [Planning].[Routines] ADD CONSTRAINT [UQ_Routines_Owner_1] UNIQUE ([OwnerId],[Id]);
GO
IF COL_LENGTH(N'Planning.RoutineSchedules',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[RoutineSchedules] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_RoutineSchedules_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[RoutineSchedules] DROP CONSTRAINT [DF_RoutineSchedules_LegacyOwner];
ALTER TABLE [Planning].[RoutineSchedules] ADD CONSTRAINT [DF_RoutineSchedules_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF COL_LENGTH(N'Planning.Steps',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[Steps] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_Steps_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[Steps] DROP CONSTRAINT [DF_Steps_LegacyOwner];
ALTER TABLE [Planning].[Steps] ADD CONSTRAINT [DF_Steps_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF OBJECT_ID(N'Planning.UQ_Steps_Owner_1') IS NULL ALTER TABLE [Planning].[Steps] ADD CONSTRAINT [UQ_Steps_Owner_1] UNIQUE ([OwnerId],[Id]);
GO
IF COL_LENGTH(N'Planning.WorkoutItems',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[WorkoutItems] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_WorkoutItems_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[WorkoutItems] DROP CONSTRAINT [DF_WorkoutItems_LegacyOwner];
ALTER TABLE [Planning].[WorkoutItems] ADD CONSTRAINT [DF_WorkoutItems_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF OBJECT_ID(N'Planning.UQ_WorkoutItems_Owner_1') IS NULL ALTER TABLE [Planning].[WorkoutItems] ADD CONSTRAINT [UQ_WorkoutItems_Owner_1] UNIQUE ([OwnerId],[WorkoutId], [Id]);
GO
IF COL_LENGTH(N'Planning.Workouts',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[Workouts] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_Workouts_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[Workouts] DROP CONSTRAINT [DF_Workouts_LegacyOwner];
ALTER TABLE [Planning].[Workouts] ADD CONSTRAINT [DF_Workouts_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id WHERE i.object_id=OBJECT_ID(N'Planning.Workouts') AND i.name=N'UQ_Workouts_CreationToken' AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[Workouts] DROP CONSTRAINT [UQ_Workouts_CreationToken];
ALTER TABLE [Planning].[Workouts] ADD CONSTRAINT [UQ_Workouts_CreationToken] UNIQUE ([OwnerId],[CreationToken]);
END;
GO
IF OBJECT_ID(N'Planning.UQ_Workouts_Owner_1') IS NULL ALTER TABLE [Planning].[Workouts] ADD CONSTRAINT [UQ_Workouts_Owner_1] UNIQUE ([OwnerId],[Id]);
GO
IF COL_LENGTH(N'Planning.WorkoutSets',N'OwnerId') IS NULL BEGIN
ALTER TABLE [Planning].[WorkoutSets] ADD [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_WorkoutSets_LegacyOwner] DEFAULT '00000000-0000-0000-0000-000000000001' WITH VALUES;
ALTER TABLE [Planning].[WorkoutSets] DROP CONSTRAINT [DF_WorkoutSets_LegacyOwner];
ALTER TABLE [Planning].[WorkoutSets] ADD CONSTRAINT [DF_WorkoutSets_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')) FOR [OwnerId];
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_ContainerItems_ParentContainer') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[ContainerItems] DROP CONSTRAINT [FK_ContainerItems_ParentContainer];
ALTER TABLE [Planning].[ContainerItems] ADD CONSTRAINT [FK_ContainerItems_ParentContainer] FOREIGN KEY ([OwnerId],[ParentContainerId]) REFERENCES [Planning].[Containers] ([OwnerId],[Id]);
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_ContainerItems_Container') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[ContainerItems] DROP CONSTRAINT [FK_ContainerItems_Container];
ALTER TABLE [Planning].[ContainerItems] ADD CONSTRAINT [FK_ContainerItems_Container] FOREIGN KEY ([OwnerId],[ContainerId]) REFERENCES [Planning].[Containers] ([OwnerId],[Id]);
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_ContainerItems_ReferencedRoutine') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[ContainerItems] DROP CONSTRAINT [FK_ContainerItems_ReferencedRoutine];
ALTER TABLE [Planning].[ContainerItems] ADD CONSTRAINT [FK_ContainerItems_ReferencedRoutine] FOREIGN KEY ([OwnerId],[ReferencedRoutineId]) REFERENCES [Planning].[Routines] ([OwnerId],[Id]);
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_ContainerItems_Step') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[ContainerItems] DROP CONSTRAINT [FK_ContainerItems_Step];
ALTER TABLE [Planning].[ContainerItems] ADD CONSTRAINT [FK_ContainerItems_Step] FOREIGN KEY ([OwnerId],[StepId]) REFERENCES [Planning].[Steps] ([OwnerId],[Id]);
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_GymRoutineItems_Routine') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[GymRoutineItems] DROP CONSTRAINT [FK_GymRoutineItems_Routine];
ALTER TABLE [Planning].[GymRoutineItems] ADD CONSTRAINT [FK_GymRoutineItems_Routine] FOREIGN KEY ([OwnerId],[RoutineId]) REFERENCES [Planning].[Routines] ([OwnerId],[Id]);
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_GymRoutineItems_Exercise') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[GymRoutineItems] DROP CONSTRAINT [FK_GymRoutineItems_Exercise];
ALTER TABLE [Planning].[GymRoutineItems] ADD CONSTRAINT [FK_GymRoutineItems_Exercise] FOREIGN KEY ([OwnerId],[ExerciseId]) REFERENCES [Planning].[Exercises] ([OwnerId],[Id]);
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_PlannerEntryDates_Entry') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[PlannerEntryDates] DROP CONSTRAINT [FK_PlannerEntryDates_Entry];
ALTER TABLE [Planning].[PlannerEntryDates] ADD CONSTRAINT [FK_PlannerEntryDates_Entry] FOREIGN KEY ([OwnerId],[EntryId]) REFERENCES [Planning].[PlannerEntries] ([OwnerId],[Id]) ON DELETE CASCADE;
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_PlannerEntryItems_Entry') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[PlannerEntryItems] DROP CONSTRAINT [FK_PlannerEntryItems_Entry];
ALTER TABLE [Planning].[PlannerEntryItems] ADD CONSTRAINT [FK_PlannerEntryItems_Entry] FOREIGN KEY ([OwnerId],[EntryId]) REFERENCES [Planning].[PlannerEntries] ([OwnerId],[Id]) ON DELETE CASCADE;
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_PlannerEntryProgress_Item') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[PlannerEntryProgress] DROP CONSTRAINT [FK_PlannerEntryProgress_Item];
ALTER TABLE [Planning].[PlannerEntryProgress] ADD CONSTRAINT [FK_PlannerEntryProgress_Item] FOREIGN KEY ([OwnerId],[EntryId],[ItemId]) REFERENCES [Planning].[PlannerEntryItems] ([OwnerId],[EntryId],[Id]) ON DELETE CASCADE;
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_PlannerEntryTimes_Entry') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[PlannerEntryTimes] DROP CONSTRAINT [FK_PlannerEntryTimes_Entry];
ALTER TABLE [Planning].[PlannerEntryTimes] ADD CONSTRAINT [FK_PlannerEntryTimes_Entry] FOREIGN KEY ([OwnerId],[EntryId]) REFERENCES [Planning].[PlannerEntries] ([OwnerId],[Id]) ON DELETE CASCADE;
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_RoutineDateOverrides_Routine') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[RoutineDateOverrides] DROP CONSTRAINT [FK_RoutineDateOverrides_Routine];
ALTER TABLE [Planning].[RoutineDateOverrides] ADD CONSTRAINT [FK_RoutineDateOverrides_Routine] FOREIGN KEY ([OwnerId],[RoutineId]) REFERENCES [Planning].[Routines] ([OwnerId],[Id]) ON DELETE CASCADE;
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_RoutineItems_ParentRoutine') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[RoutineItems] DROP CONSTRAINT [FK_RoutineItems_ParentRoutine];
ALTER TABLE [Planning].[RoutineItems] ADD CONSTRAINT [FK_RoutineItems_ParentRoutine] FOREIGN KEY ([OwnerId],[ParentRoutineId]) REFERENCES [Planning].[Routines] ([OwnerId],[Id]);
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_RoutineItems_Container') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[RoutineItems] DROP CONSTRAINT [FK_RoutineItems_Container];
ALTER TABLE [Planning].[RoutineItems] ADD CONSTRAINT [FK_RoutineItems_Container] FOREIGN KEY ([OwnerId],[ContainerId]) REFERENCES [Planning].[Containers] ([OwnerId],[Id]);
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_RoutineItems_ReferencedRoutine') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[RoutineItems] DROP CONSTRAINT [FK_RoutineItems_ReferencedRoutine];
ALTER TABLE [Planning].[RoutineItems] ADD CONSTRAINT [FK_RoutineItems_ReferencedRoutine] FOREIGN KEY ([OwnerId],[ReferencedRoutineId]) REFERENCES [Planning].[Routines] ([OwnerId],[Id]);
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_RoutineItems_Step') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[RoutineItems] DROP CONSTRAINT [FK_RoutineItems_Step];
ALTER TABLE [Planning].[RoutineItems] ADD CONSTRAINT [FK_RoutineItems_Step] FOREIGN KEY ([OwnerId],[StepId]) REFERENCES [Planning].[Steps] ([OwnerId],[Id]);
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_RoutineSchedules_Routine') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[RoutineSchedules] DROP CONSTRAINT [FK_RoutineSchedules_Routine];
ALTER TABLE [Planning].[RoutineSchedules] ADD CONSTRAINT [FK_RoutineSchedules_Routine] FOREIGN KEY ([OwnerId],[RoutineId]) REFERENCES [Planning].[Routines] ([OwnerId],[Id]) ON DELETE CASCADE;
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_WorkoutItems_Workout') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[WorkoutItems] DROP CONSTRAINT [FK_WorkoutItems_Workout];
ALTER TABLE [Planning].[WorkoutItems] ADD CONSTRAINT [FK_WorkoutItems_Workout] FOREIGN KEY ([OwnerId],[WorkoutId]) REFERENCES [Planning].[Workouts] ([OwnerId],[Id]) ON DELETE CASCADE;
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_WorkoutItems_Exercise') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[WorkoutItems] DROP CONSTRAINT [FK_WorkoutItems_Exercise];
ALTER TABLE [Planning].[WorkoutItems] ADD CONSTRAINT [FK_WorkoutItems_Exercise] FOREIGN KEY ([OwnerId],[ExerciseId]) REFERENCES [Planning].[Exercises] ([OwnerId],[Id]);
END;
GO
IF NOT EXISTS(SELECT 1 FROM sys.foreign_key_columns fc JOIN sys.columns c ON c.object_id=fc.parent_object_id AND c.column_id=fc.parent_column_id WHERE fc.constraint_object_id=OBJECT_ID(N'Planning.FK_WorkoutSets_Item') AND c.name='OwnerId') BEGIN
ALTER TABLE [Planning].[WorkoutSets] DROP CONSTRAINT [FK_WorkoutSets_Item];
ALTER TABLE [Planning].[WorkoutSets] ADD CONSTRAINT [FK_WorkoutSets_Item] FOREIGN KEY ([OwnerId],[WorkoutId], [ItemId]) REFERENCES [Planning].[WorkoutItems] ([OwnerId],[WorkoutId], [Id]) ON DELETE CASCADE;
END;
GO