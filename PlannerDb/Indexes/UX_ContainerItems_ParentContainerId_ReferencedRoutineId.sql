/* Prevents the same routine from being linked twice inside one parent container. */
CREATE UNIQUE INDEX [UX_ContainerItems_ParentContainerId_ReferencedRoutineId]
    ON [Planning].[ContainerItems] ([ParentContainerId], [ReferencedRoutineId])
    WHERE [ReferencedRoutineId] IS NOT NULL;
