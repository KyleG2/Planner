-- Anonymous visitor identities. Purged rows retain only random identifiers and timestamps so a
-- delayed request can never recreate data for a retired owner. No email, password or IP is stored.
CREATE TABLE [PlanningInternal].[DemoSessions]
(
    [Id] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [PK_DemoSessions] PRIMARY KEY,
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [UQ_DemoSessions_Owner] UNIQUE,
    [CreationToken] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [UQ_DemoSessions_Creation] UNIQUE,
    [StartedAtUtc] DATETIME2(3) NOT NULL,
    [LastActiveAtUtc] DATETIME2(3) NOT NULL,
    [ExpiresAtUtc] DATETIME2(3) NOT NULL,
    [IdleMinutes] INT NOT NULL,
    [State] VARCHAR(10) NOT NULL,
    [SeedVersion] VARCHAR(30) NOT NULL,
    [PurgedAtUtc] DATETIME2(3) NULL,
    CONSTRAINT [CK_DemoSessions_State] CHECK ([State] IN ('Active','Ended','Purged')),
    CONSTRAINT [CK_DemoSessions_Idle] CHECK ([IdleMinutes] BETWEEN 1 AND 120),
    CONSTRAINT [CK_DemoSessions_Expiry] CHECK ([ExpiresAtUtc]>[StartedAtUtc]),
    CONSTRAINT [CK_DemoSessions_Owner] CHECK ([OwnerId] NOT IN ('00000000-0000-0000-0000-000000000000','00000000-0000-0000-0000-000000000001'))
);
GO
CREATE INDEX [IX_DemoSessions_Cleanup] ON [PlanningInternal].[DemoSessions]([State],[ExpiresAtUtc]);
