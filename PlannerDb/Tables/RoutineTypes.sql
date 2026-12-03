/*
Purpose:
    Lookup table for stable routine-type codes such as Regular and Gym.
Key rules:
    Code is unique and non-blank. Application code should use Code rather than
    assuming that a particular numeric Id always represents a particular type.
*/
CREATE TABLE [Planning].[RoutineTypes]
(
    [Id] INT IDENTITY(1, 1) NOT NULL,
    [Code] NVARCHAR(50) NOT NULL,

    CONSTRAINT [PK_RoutineTypes]
        PRIMARY KEY ([Id]),

    CONSTRAINT [UQ_RoutineTypes_Code]
        UNIQUE ([Code]),

    CONSTRAINT [CK_RoutineTypes_Code_NotBlank]
        CHECK (LEN(LTRIM(RTRIM([Code]))) > 0)
);
