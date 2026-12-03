/* Supports finding/removing every top-level reference to a routine being deleted. */
CREATE INDEX [IX_RoutineItems_ReferencedRoutineId]
    ON [Planning].[RoutineItems] ([ReferencedRoutineId])
    WHERE [ReferencedRoutineId] IS NOT NULL;
