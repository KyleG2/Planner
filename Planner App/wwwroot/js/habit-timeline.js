// Same inclusive-start/exclusive-retirement rule as HabitTimeline.At on the server.
(function(host){
    "use strict";
    function at(habit,date){
        if(habit.effectiveFrom&&date<habit.effectiveFrom||habit.retiredFrom&&date>=habit.retiredFrom)return null;
        const version=(habit.versions||[]).filter(v=>v.from<=date).sort((a,b)=>b.from.localeCompare(a.from))[0];
        return version?{...habit,...version}:habit;
    }
    function forRecord(habit,date,today,editableFrom){
        if(date<editableFrom || date>today) return null;
        if(!habit.effectiveFrom || date>=habit.effectiveFrom) return at(habit,date);
        if(habit.effectiveFrom>today || habit.replacesHabitId || habit.retiredFrom && habit.retiredFrom<=today) return null;
        return at(habit,habit.effectiveFrom);
    }
    const api=Object.freeze({at,forRecord});
    if(typeof module!=="undefined"&&module.exports)module.exports=api;else host.PlannerHabitTimeline=api;
})(globalThis);
