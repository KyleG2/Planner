/*
Purpose:
    Private implementation schema for helper procedures used by the public
    Planning procedures. The application role is not granted access here.
    Both schemas are owned by dbo so SQL Server ownership chaining permits
    public procedures to call these helpers safely.
*/
CREATE SCHEMA [PlanningInternal] AUTHORIZATION [dbo];
