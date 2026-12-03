/*
Enforces one item per position within a container and efficiently returns the
container's mixed item sequence in display order.
*/
CREATE UNIQUE INDEX [IX_ContainerItems_ParentContainerId_Position]
    ON [Planning].[ContainerItems] ([ParentContainerId], [Position]);
