-- An object GRANT cannot override a schema DENY from the previous procedure-only model.
-- Fresh databases create the role later; existing databases remove that denial before deployment.
IF DATABASE_PRINCIPAL_ID(N'PlannerApplication') IS NOT NULL AND SCHEMA_ID(N'Planning') IS NOT NULL
    REVOKE SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[Planning] FROM [PlannerApplication];
GO
IF DATABASE_PRINCIPAL_ID(N'PlannerApplication') IS NOT NULL AND OBJECT_ID(N'Planning.EditorDrafts',N'U') IS NOT NULL
    REVOKE UPDATE ON OBJECT::[Planning].[EditorDrafts] FROM [PlannerApplication];
GO
