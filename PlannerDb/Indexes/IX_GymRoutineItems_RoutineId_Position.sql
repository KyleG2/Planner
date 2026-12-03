/* Enforces and supports one ordered Gym item sequence per Gym routine. */
CREATE UNIQUE INDEX [IX_GymRoutineItems_RoutineId_Position]
    ON [Planning].[GymRoutineItems] ([RoutineId], [Position]);
