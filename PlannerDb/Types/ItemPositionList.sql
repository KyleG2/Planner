/*
Purpose:
    Table-valued parameter used to submit a complete sibling order in one call.
Important:
    Id is the placement-row Id (RoutineItems.Id, ContainerItems.Id, or
    GymRoutineItems.Id for the matching reorder procedure), not a content Id.
    Both item Ids and requested positions must be unique; positions are positive.
*/
CREATE TYPE [Planning].[ItemPositionList] AS TABLE
(
    [Id] INT NOT NULL,
    [Position] INT NOT NULL,

    PRIMARY KEY ([Id]),
    UNIQUE ([Position]),
    CHECK ([Position] > 0)
);
