// Same inclusive-start/exclusive-retirement rule as HabitTimeline.At on the server.
(function(host){
    "use strict";
    function at(habit,date){
        if(habit.effectiveFrom&&date<habit.effectiveFrom||habit.retiredFrom&&date>=habit.retiredFrom)return null;
        const version=(habit.versions||[]).filter(v=>v.from<=date).sort((a,b)=>b.from.localeCompare(a.from))[0];
        return version?{...habit,...version}:habit;
    }
    const api=Object.freeze({at});
    if(typeof module!=="undefined"&&module.exports)module.exports=api;else host.PlannerHabitTimeline=api;
})(globalThis);
