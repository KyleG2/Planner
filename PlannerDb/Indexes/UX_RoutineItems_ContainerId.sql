/*
Prevents a container from having two top-level routine placements. The equivalent
index on ContainerItems covers nested placements; procedures enforce uniqueness
across both tables because one SQL index cannot span two tables.
*/
CREATE UNIQUE INDEX [UX_RoutineItems_ContainerId]
    ON [Planning].[RoutineItems] ([ContainerId])
    WHERE [ContainerId] IS NOT NULL;
