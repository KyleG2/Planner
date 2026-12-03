/* Supports filtering/joining routines by their RoutineTypes foreign key. */
CREATE INDEX [IX_Routines_TypeId]
    ON [Planning].[Routines] ([TypeId]);
