/* Prevents the same routine from being linked twice under one parent routine. */
CREATE UNIQUE INDEX [UX_RoutineItems_ParentRoutineId_ReferencedRoutineId]
    ON [Planning].[RoutineItems] ([ParentRoutineId], [ReferencedRoutineId])
    WHERE [ReferencedRoutineId] IS NOT NULL;
