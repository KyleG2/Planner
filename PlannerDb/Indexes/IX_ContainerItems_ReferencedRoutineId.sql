/* Supports finding/removing every container-owned reference to a routine being deleted. */
CREATE INDEX [IX_ContainerItems_ReferencedRoutineId]
    ON [Planning].[ContainerItems] ([ReferencedRoutineId])
    WHERE [ReferencedRoutineId] IS NOT NULL;
