/*
Prevents a step from having two top-level routine placements. Procedures also
check ContainerItems to enforce exactly one placement across both item tables.
*/
CREATE UNIQUE INDEX [UX_RoutineItems_StepId]
    ON [Planning].[RoutineItems] ([StepId])
    WHERE [StepId] IS NOT NULL;
