-- Kept separate from the legacy upgrade permission bundle: the demo procedure is present in a
-- full schema deployment, while existing personal-planner upgrades need not install demo routes.
GRANT EXECUTE ON OBJECT::[PlanningInternal].[DemoSession] TO [PlannerApplication];
