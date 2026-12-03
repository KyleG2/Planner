CREATE UNIQUE INDEX [UX_HabitBooks_Month] ON [Planning].[HabitBooks]([OwnerId],[Month]) WHERE [Month] IS NOT NULL;
