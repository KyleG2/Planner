// Print-only projections of the same saved API views. Pure functions keep ordering/filtering
// testable without a browser and never turn paper checkboxes into planner commands.
(function (host) {
    "use strict";
    const date = value => value ? new Date(value + "T12:00:00Z").toLocaleDateString("en-GB",
        { timeZone:"UTC", day:"numeric", month:"long", year:"numeric" }) : "";
    const doneOrder = (a,b) => (a.completedAtUtc || "").localeCompare(b.completedAtUtc || "") ||
        (a.sequence ?? a.position ?? 0) - (b.sequence ?? b.position ?? 0);
    function completionDate(value) {
        if (!value) return "";
        const parts = Object.fromEntries(new Intl.DateTimeFormat("en-GB", { timeZone:"Europe/London",
            year:"numeric", month:"2-digit", day:"2-digit" }).formatToParts(new Date(value)).map(p=>[p.type,p.value]));
        return parts.year + "-" + parts.month + "-" + parts.day;
    }
    function day(snapshot, includeCompleted, {timed=true,whenever=true,hidePaths=false}={}) {
        if (snapshot.historyStatus === "Unavailable") throw Error("No captured history is available for this day.");
        const rows = snapshot.items.map((item,index) => ({
            id:"day-" + index, compact:hidePaths, text:[item.title,hidePaths ? "" : item.group].filter(Boolean).join("\n"), checked:item.isCompleted,
            meta:[item.immediatelyAfter ? "Then" : "",item.time,
                ["Workout","Permanent list"].includes(item.type) ? item.type : "",
                item.type==="Appointment / event" && item.origin>snapshot.today ? "Upcoming" :
                item.isLocked && !item.isCompleted ? (snapshot.historyStatus === "Captured" ? "Captured" : "Inactive") : "",
                item.isCompleted && completionDate(item.completedAtUtc) > snapshot.date
                    ? "Completed " + date(completionDate(item.completedAtUtc)) : ""].filter(Boolean).join(" · "),
            original:item, fragment:0, offset:0
        }));
        const pending=rows.filter(r=>!r.checked), completed=rows.filter(r=>r.checked).sort((a,b)=>doneOrder(a.original,b.original));
        return { title:"Day Plan — " + date(snapshot.date), context:snapshot.historyStatus === "Captured" ? "Captured historical plan" : "",
            sections:[{title:"Timed",rows:timed ? pending.filter(r=>r.original.time) : []},
                {title:"Whenever",rows:whenever ? pending.filter(r=>!r.original.time) : []},
                {title:"Completed",rows:includeCompleted ? completed : []}] };
    }
    function todo(view, includeCompleted) {
        const e=view.entry, single=["S","T"].includes(e.type);
        const identity=view.isTemplate ? "Blank template for future lists" : e.type === "P" ? "Permanent list" :
            view.occurrenceDate ? date(view.occurrenceDate) : e.date ? date(e.date) : "Unscheduled";
        let rows;
        if(e.type === "S" || e.type === "T") rows=[{id:"todo-single",text:e.title,checked:(e.type === "T" ? !!e.completedThroughDate && !!view.occurrenceDate && view.occurrenceDate <= e.completedThroughDate : !!e.completedAtUtc),meta:"",fragment:0,offset:0,group:(e.type === "T" ? !!e.completedThroughDate && !!view.occurrenceDate && view.occurrenceDate <= e.completedThroughDate : !!e.completedAtUtc) ? "Completed" : "Pending"}];
        else rows=view.items.map((item,index)=>({id:"todo-" + index,text:item.text,checked:!view.isTemplate && !!item.isChecked,
            meta:"",fragment:0,offset:0,group:!view.isTemplate && item.isChecked ? "Completed" : "Pending",original:item}));
        const pending=rows.filter(r=>!r.checked),completed=rows.filter(r=>r.checked).sort((a,b)=>doneOrder(a.original || {},b.original || {}));
        return { title:single ? "" : e.title, single,
            context:["Permanent list","Unscheduled"].includes(identity) ? "" : identity,
            warning:view.isArchived ? "Archived occurrence: previous checkmarks are unavailable; current list contents are shown." : "",
            rows:pending.concat(includeCompleted ? completed : []) };
    }
    // Combine independent tasks at the position of the first one. The renderer
    // then measures, splits and duplicates this set exactly like a checklist.
    function todoSets(snapshots,includeCompleted) {
        const lists=snapshots.map(view=>todo(view,includeCompleted));
        const singles=lists.filter(list=>list.single);
        if(singles.length<2)return lists;
        const visible=singles.filter(list=>list.rows.length);
        const shared=visible.length && visible.every(list=>list.context===visible[0].context) ? visible[0].context : "";
        const rows=visible.flatMap((list,index)=>list.rows.map(row=>({...row,
            id:"single-"+index, meta:[shared ? "" : list.context,list.warning].filter(Boolean).join(" · ")
        })));
        const combined={title:"Single to-dos",single:true,context:shared,rows};
        return lists.filter(list=>!list.single || list===singles[0]).map(list=>list.single?combined:list);
    }

    // Long-edge duplex: a front slot's horizontal mirror is its matching back slot.
    // Every selected content card occurs once; empty slots carry no task/check state.
    const presets=Object.freeze({small:{height:80,slots:6},standard:{height:130,slots:4},tall:{height:260,slots:2}});
    function sheets(cards, duplex, slots=4) {
        if(![2,4,6].includes(slots))throw Error("Choose a supported card size.");
        const result=[];
        if(!duplex) {
            for(let i=0;i<cards.length;i+=slots)result.push({face:"",sheet:i/slots+1,slots:Array.from({length:slots},(_,j)=>cards[i+j] ?? null)});
        } else {
            const pairs=[];
            for(let i=0;i<cards.length;) {
                const front=cards[i++],next=cards[i];
                // A new list/occurrence/copy always starts on a fresh physical card.
                const back=next && (front.dataset?.setKey ?? front.setKey)===(next.dataset?.setKey ?? next.setKey) ? cards[i++] : null;
                pairs.push({front,back});
            }
            for(let i=0;i<pairs.length;i+=slots) {
                const front=Array(slots).fill(null),back=Array(slots).fill(null),sheet=i/slots+1;
                for(let slot=0;slot<slots;slot++) {front[slot]=pairs[i+slot]?.front ?? null;back[slot^1]=pairs[i+slot]?.back ?? null;}
                result.push({face:"Front",sheet,slots:front});
                // Interior alignment backs keep later sheets in phase in a duplex print job.
                // Never emit an unused terminal back page.
                if(back.some(Boolean)||i+slots<pairs.length)result.push({face:"Back",sheet,alignment:!back.some(Boolean),slots:back});
            }
        }
        return result;
    }
    const api={date,day,todo,todoSets,sheets,presets};
    if(typeof module !== "undefined" && module.exports) module.exports=api;
    else host.PlannerPrintModel=Object.freeze(api);
})(globalThis);
