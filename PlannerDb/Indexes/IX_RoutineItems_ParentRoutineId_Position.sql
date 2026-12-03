/*
Enforces one item per position within a routine and efficiently returns the
routine's mixed item sequence in display order.
*/
CREATE UNIQUE INDEX [IX_RoutineItems_ParentRoutineId_Position]
    ON [Planning].[RoutineItems] ([ParentRoutineId], [Position]);
