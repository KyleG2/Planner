/*
Prevents a container from being nested in two ContainerItems rows. Procedures
also check RoutineItems to enforce exactly one placement across both tables.
*/
CREATE UNIQUE INDEX [UX_ContainerItems_ContainerId]
    ON [Planning].[ContainerItems] ([ContainerId])
    WHERE [ContainerId] IS NOT NULL;
