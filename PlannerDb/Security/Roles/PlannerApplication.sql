/*
Purpose:
    Database role intended for the MVC/API application identity.
Deployment note:
    Creating the role does not add a user to it; the deployed database user must
    later be assigned with ALTER ROLE ... ADD MEMBER.
*/
CREATE ROLE [PlannerApplication] AUTHORIZATION [dbo];
