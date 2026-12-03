CREATE SECURITY POLICY [PlanningInternal].[EditorDraftOwnerPolicy]
ADD FILTER PREDICATE [PlanningInternal].[OwnerPredicate]([OwnerId]) ON [Planning].[EditorDrafts],
ADD BLOCK PREDICATE [PlanningInternal].[OwnerPredicate]([OwnerId]) ON [Planning].[EditorDrafts] AFTER INSERT,
ADD BLOCK PREDICATE [PlanningInternal].[OwnerPredicate]([OwnerId]) ON [Planning].[EditorDrafts] AFTER UPDATE
WITH (STATE=ON,SCHEMABINDING=ON);
