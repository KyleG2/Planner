/*
Prevents a step from being nested in two ContainerItems rows. Procedures also
check RoutineItems to enforce exactly one placement across both tables.
*/
CREATE UNIQUE INDEX [UX_ContainerItems_StepId]
    ON [Planning].[ContainerItems] ([StepId])
    WHERE [StepId] IS NOT NULL;
