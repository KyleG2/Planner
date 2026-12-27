// Standalone scheduling and structural drafts read and stage exactly the same assignment.
window.PlannerSchedule = (() => {
    const ui = () => PlannerEntries;
    const clone = value => structuredClone(value);
    const clock = value => value?.slice(0,5) || "";
    const weekday = date => (new Date(date+"T12:00:00Z").getUTCDay()+6)%7;
    const shifted = (date,days) => { const d=new Date(date+"T12:00:00Z"); d.setUTCDate(d.getUTCDate()+days); return d.toISOString().slice(0,10); };
    function fromEntry(entry) {
        if (!entry) return {dates:[],times:[],sameTimeEveryDay:true,repeat:false};
        return {...entry,repeat:!!(entry.isScheduled && (entry.weekdayMask||entry.dayKind||entry.intervalEvery)),
            dates:entry.isScheduled && entry.date ? [{date:entry.date,isIncluded:true}] : clone(entry.dates || [])};
    }
    function ruleMatches(rule,date,context) {
        if (!rule.repeat || date<rule.ruleStart) return false;
        if (rule.intervalEvery) {
            const anchor=rule.intervalStartDate;
            if (!anchor || date<anchor) return false;
            const start=new Date(anchor+"T12:00:00Z"),target=new Date(date+"T12:00:00Z"),days=(target-start)/86400000;
            if (rule.intervalUnit==="D" || rule.intervalUnit==="W") return days%(rule.intervalEvery*(rule.intervalUnit==="W"?7:1))===0;
            const months=(target.getUTCFullYear()-start.getUTCFullYear())*12+target.getUTCMonth()-start.getUTCMonth();
            const last=new Date(Date.UTC(target.getUTCFullYear(),target.getUTCMonth()+1,0)).getUTCDate();
            return months%(rule.intervalEvery*(rule.intervalUnit==="Y"?12:1))===0 && target.getUTCDate()===Math.min(start.getUTCDate(),last);
        }
        const category=rule.dayKind==="W"?context.workdays?.includes(date):rule.dayKind==="H"&&context.holidays?.includes(date);
        const day=!!(rule.weekdayMask & (1<<weekday(date)));
        return rule.dayKind && rule.weekdayMask ? (rule.weekdayMode==="O"?category&&day:category||day) : category||day;
    }
    function timeOn(s,date) {
        const exact=s.dates?.find(item=>item.date===date);
        return clock(exact?.overrideTime ? exact.time : s.sameTimeEveryDay!==false ? (s.clockSteps?.filter(x=>x.from<=date).at(-1)?.time||s.time) : s.times?.find(t=>t.weekday===weekday(date))?.start);
    }
    function describe(s) {
        const dates=(s.dates||[]).filter(d=>d.isIncluded);
        const rule=s.repeat ? ui().describe({...s,isRecurring:true,isScheduled:true,type:"T"}) : "";
        return [rule,dates.length===1?ui().date(dates[0].date):dates.length?dates.length+" selected dates":"",clock(s.time)].filter(Boolean).join(" · ") || "Unscheduled";
    }
    const scopePicker = '<label>Apply changes to<select class="form-select" data-schedule="scope"><option value="one">This occurrence</option><option value="series">This and future occurrences</option></select></label>';
    function mount(holder,initial,context,options={}) {
        const original=clone(options.saved || initial),s=clone(initial),esc=ui().escape;
        holder.classList.add("assignment-editor");
        const timing=options.kind==="R" ? options.timing : null;
        const asClock=m=>m==null?"":String(Math.floor(m%1440/60)).padStart(2,"0")+":"+String(m%60).padStart(2,"0");
        const inherited=asClock(timing?.start);
        let moveTo=null;
        let shifts=clone(s.containerShifts||[]);
        const startingDates=s.onlyOccurrence ? [...(original.dates||[]),...(s.dates||[])] : (s.dates||[]);
        const rows=new Map(startingDates.filter(d=>d.date>=context.today).map(d=>[d.date,{...d}]));
        const minEffective=options.completedThroughDate>=context.today ? shifted(options.completedThroughDate,1) : context.today;
        const get=name=>holder.querySelector('[data-schedule="'+name+'"]');
        const scopeDate=options.occurrence;
        const specific=scopeDate && (options.series || timing && rows.get(scopeDate)?.isIncluded) && scopeDate>=context.today && (!options.completedThroughDate || scopeDate>options.completedThroughDate);
        const appointment=options.type==="A",progress=s.progression;
        const button=(key,label)=>'<button type="button" class="btn btn-outline-primary" data-schedule="'+key+'">'+label+'</button>';
        const field=(key,label,type="time",extra="")=>'<label>'+label+'<input class="form-control" type="'+type+'" data-schedule="'+key+'" '+extra+'></label>';
        const page=(key,title,content)=>'<section data-page="'+key+'" hidden><h3 class="h5">'+title+'</h3>'+content+
            '<div class="schedule-return">'+(key==="calendar"?button("back","Cancel"):"")+button(key+"Done",key==="calendar"?"Use dates & return":"Done")+'</div></section>';
        const link=(key,label)=>'<button type="button" class="schedule-link" data-open="'+key+'">'+label+'<small></small><span aria-hidden="true">›</span></button>';
        const first=specific?scopeDate:minEffective;
        holder.innerHTML='<section data-page="main">'+(specific?scopePicker:"")+
            '<section class="assignment-dates"><div class="date-tools"><h3 class="h6 mb-0">Dates</h3>'+button("calendar","Select on schedule")+'</div>'+
            '<div class="schedule-scroll"><table class="assignment-date-table"><tbody data-schedule="rows"></tbody></table></div>'+
            '<div class="date-tools">'+button("add","+ Another date")+button("undo","Undo removal")+'</div><details data-schedule="exceptions"><summary></summary><div></div></details></section>'+
            '<div class="schedule-links">'+link("rulePage","Repeat")+link("clocks","Time changes")+link("alerts","Reminders")+'</div>'+
            '<p class="small" data-schedule="comparison" hidden></p></section>'+
            page("calendar","Select dates",'<div class="date-tools">'+button("prev","‹ Previous")+'<strong data-schedule="month"></strong>'+button("next","Next ›")+'</div><div class="schedule-month" data-schedule="grid"></div><small>Green marks selected dates. Dots mark workdays and holidays.</small>')+
            page("rulePage","Repeat",'<label class="form-check"><input type="checkbox" class="form-check-input" data-schedule="repeat"> Repeat this plan</label>'+field("ruleStart","Starting on","date")+'<div data-schedule="rule"></div><p class="small" data-schedule="preview"></p>')+
            page("clocks","Times",(appointment?'<label><input type="checkbox" data-schedule="allDay"> All day</label>':'')+
            '<div data-schedule="series"><label>Timing<select class="form-select" data-schedule="style"><option value="fixed">Same time</option><option value="week">By weekday</option><option value="gradual">Gradual change</option></select></label>'+
            '<div class="entry-fields" data-schedule="common">'+field("time",appointment?"Start":"Start (optional)")+(appointment?field("end","End"):"")+'</div>'+
            '<div data-schedule="week"></div><div data-schedule="progress"><div class="entry-fields"><label>Shift<select class="form-select" data-schedule="direction"><option value="-1">Earlier</option><option value="1">Later</option></select></label>'+
            field("minutes","Minutes","number",'min="1" max="1439" value="15"')+field("frequency","Every N occurrences","number",'min="1" max="999" value="1"')+field("limit","Until")+
            '</div><p class="small mt-2" data-schedule="example"></p></div></div><div data-schedule="adjust"></div>')+
            page("alerts","Reminders",'<div data-schedule="reminders"></div>')+
            '<p class="text-danger" role="alert" data-schedule="error"></p>';
        if(specific)get("scope").value=(s.onlyOccurrence || !s.effectiveFrom)?"one":"series";
        get("repeat").checked=!!s.repeat;
        get("ruleStart").min=first;get("ruleStart").max=context.maxDate;
        get("ruleStart").value=s.ruleStart>first?s.ruleStart:first;
        get("style").value=progress?"gradual":s.sameTimeEveryDay===false?"week":"fixed";
        get("time").value=clock(s.time);
        if(appointment){get("end").value=clock(s.endTime)||"10:00";get("time").value||="09:00";get("allDay").checked=!!s.isAllDay;}
        if(progress){
            get("direction").value=Math.sign(progress.minutes); get("minutes").value=Math.abs(progress.minutes);
            get("frequency").value=progress.every;get("limit").value=progress.limit;
        }
        const allDay=()=>!!get("allDay")?.checked;
        const weekly=()=>!allDay()&&get("style").value==="week";
        const gradual=()=>!allDay()&&get("style").value==="gradual"&&get("repeat").checked;
        const minutes=value=>Number(value.slice(0,2))*60+Number(value.slice(3));
        const timingPanel=get("adjust");
        if(timing) {

            timingPanel.innerHTML='<p class="small text-muted" data-anchor></p><details><summary>Adjust containers</summary><div data-containers></div></details><button type="button" class="btn btn-sm btn-outline-secondary my-2">Reset to usual times</button><p data-warning class="small text-warning-emphasis" role="status"></p>';
            timingPanel.querySelector("details").hidden=!timing.containers?.length;
            timingPanel.querySelector("button").onclick=()=>{
                const from=specific?scopeDate:context.today;
                if(one()){
                    const row=rows.get(scopeDate)||{date:scopeDate,isIncluded:true};
                    rows.set(scopeDate,{...row,overrideTime:false,time:null});
                    shifts=shifts.filter(x=>!x.single||x.from!==scopeDate);
                } else {
                    get("time").value="";get("style").value="fixed";
                    shifts=shifts.filter(x=>x.single ? !specific||x.from!==from : x.from<from);
                    for(const key of new Set(shifts.filter(x=>!x.single).map(x=>x.key)))
                        shifts.push({key,minutes:0,single:false,from});
                    if(scopeDate && rows.has(scopeDate)) Object.assign(rows.get(scopeDate),{overrideTime:false,time:null});
                }
                changed=true;sync();
            };
        }
        get("week").innerHTML=ui().days.map((day,i)=>'<label>'+day+'<input class="form-control" type="time" data-week="'+i+'" value="'+esc(clock(s.times?.find(t=>t.weekday===i)?.start)||(appointment?get("time").value:""))+'">'+(appointment?'<input type="time" class="form-control" aria-label="'+day+' end" value="'+esc(clock(s.times?.find(t=>t.weekday===i)?.end)||(appointment?get("end").value:""))+'">':'')+'</label>').join("");
        const repeat=ui().mountRecurrence(get("rule"),s,context);
        const one=()=>specific && get("scope").value==="one";
        function adjustment(key,date,single) {
            return shifts.filter(x=>x.key===key&&(x.single ? single&&x.from===date : x.from<=date))
                .sort((a,b)=>Number(b.single)-Number(a.single)||b.from.localeCompare(a.from))[0]?.minutes??0;
        }
        function showTiming() {
            if(!timing)return;
            const from=specific?scopeDate:context.today;
            const controls=timingPanel.querySelector("[data-containers]");
            controls.replaceChildren();
            for(const c of timing.containers||[]){
                const label=document.createElement("label"),input=document.createElement("input");
                label.className="d-block my-2";
                label.textContent=c.title+" · minutes earlier (−) or later (+)";
                input.className="form-control";input.type="number";input.min=-1439;input.max=1439;
                input.value=adjustment(c.key,from,!!one());
                input.oninput=()=>{
                    if(!input.validity.valid)return;
                    const single=!!one();
                    shifts=shifts.filter(x=>x.key!==c.key || (single ? !x.single||x.from!==from :
                        x.single ? !specific||x.from!==from : x.from<from));
                    shifts.push({key:c.key,minutes:Number(input.value),single,from});
                    changed=true;notify();
                };
                const preview=document.createElement("small");preview.className="text-muted";
                label.append(input,preview);controls.append(label);
            }
        }
        function read(){
            if(one()){
                const row=rows.get(scopeDate);
                const exact=!!row?.overrideTime;

                return {...original,...(moveTo&&row?.isIncluded?{moveTo}:{}),...(timing?{containerShifts:shifts}:{}),onlyOccurrence:scopeDate,effectiveFrom:scopeDate,dates:[{
                    date:scopeDate,isIncluded:row?.isIncluded??true,overrideTime:timing||appointment?exact:true,
                    time:exact?row.time:timing||appointment?null:timeOn(original,scopeDate)||null,
                    endTime:exact?row.endTime:null
                }]};
            }
            const repeating=get("repeat").checked;
            const rule=repeating?repeat.read(true,true):null;
            return {...(s.containerShifts||timing?{containerShifts:shifts}:{}),...rule,
                ruleStart:repeating&&!rule?.intervalEvery?get("ruleStart").value||null:null,
                repeat:repeating,sameTimeEveryDay:!weekly(),isAllDay:allDay(),
                time:weekly()||allDay()?null:get("time").value||null,endTime:weekly()||allDay()?null:get("end")?.value||null,
                progression:gradual()?{minutes:get("direction").value*get("minutes").value,every:Number(get("frequency").value),limit:get("limit").value}:null,
                times:!weekly()?[]:[...holder.querySelectorAll("[data-week]")].map(input=>({weekday:Number(input.dataset.week),start:input.value||null,end:appointment?input.nextElementSibling.value||null:null})),
                dates:[...rows.values()].sort((a,b)=>a.date.localeCompare(b.date)).map(r=>allDay()?{...r,overrideTime:false,time:null,endTime:null}:r),
                effectiveFrom:specific?scopeDate:(s.effectiveFrom||(minEffective!==context.today?minEffective:null)),onlyOccurrence:null};
        }
        function sameProgression(draft){
            return original.clockSteps?.length&&draft.progression&&(original.ruleStart||first)===(draft.ruleStart||first)&&
                ["time","intervalEvery","intervalUnit","intervalStartDate","weekdayMask","weekdayMode","dayKind"].every(k=>(original[k]??null)===(draft[k]??null))&&
                ["minutes","every","limit"].every(k=>original.progression?.[k]===draft.progression[k]);
        }
        function notify() {
            const result=read();
            get("error").textContent="";
            const first=result.effectiveFrom||context.today;
            const dates=[];
            if(one()) { if(result.dates[0].isIncluded) dates.push(scopeDate); }
            else if(result.repeat) {
                // The preview only needs the next few dates. Manual-only schedules
                // already have a sorted set of dates in the editor.
                for(let date=first;date<=context.maxDate&&dates.length<3;date=shifted(date,1))
                    if(rows.get(date)?.isIncluded ?? ruleMatches(result,date,context)) dates.push(date);
            } else {
                const next=result.dates.find(row=>row.isIncluded&&row.date>=first);
                if(next)dates.push(next.date);
            }
            const preview=get("preview");
            preview.hidden=one() || !result.repeat;
            preview.textContent=preview.hidden ? "" : dates.length ? "Next: "+dates.slice(0,3).map(ui().date).join(", ") : "No dates match this rule.";
            if(timing) {
                const date=scopeDate||dates[0]||first;
                const value=timeOn(result,date)||inherited;
                const delta=value&&inherited?Number(value.slice(0,2))*60+Number(value.slice(3))-timing.start%1440:0;
                timingPanel.querySelector("[data-anchor]").textContent=(inherited?"Usual start "+inherited+". ":"")+
                    "Changing the start shifts timed steps and their reminders together. Untimed steps stay flexible.";
                const offset=c=>[...(c.parents||[]),c.key].reduce((sum,key)=>sum+adjustment(key,date,!!one()),0);
                timingPanel.querySelectorAll("[data-containers] small").forEach((output,index)=>{
                    const c=timing.containers[index],minute=c.start+delta+offset(c);
                    output.textContent=minute<0?"Before the start of this day":(minute>=1440?"Day "+(1+Math.floor(minute/1440))+" · ":"")+asClock(minute);
                });
                const overnight=timing.end+delta>=1440 || timing.containers?.some(c=>c.end+delta+offset(c)>=1440);
                timingPanel.querySelector("[data-warning]").textContent=overnight?"Some items continue past midnight. Check the next day.":"";
            }
            linkFor("rulePage").querySelector("small").textContent=result.repeat?describe({...result,dates:[],time:null}):"Off";
            linkFor("clocks").querySelector("small").textContent=allDay()?"All day":weekly()?"By weekday":gradual()?(result.time||"Start")+" → "+(result.progression.limit||"Limit"):result.time||inherited||"Optional";
            if(gradual()&&!one()){
                const p=result.progression;
                const example=[];
                if(sameProgression(result)){
                    for(const step of original.clockSteps.filter(x=>x.from>=first).slice(0,5))
                        example.push(ui().date(step.from)+" · "+step.time);
                    if(!example.length)example.push("Limit reached · "+p.limit);
                }else if(result.time&&p.limit&&p.every&&p.minutes){
                    const start=minutes(result.time),limit=minutes(p.limit);
                    let i=0;
                    for(let d=first;d<=context.maxDate&&example.length<5;d=shifted(d,1)){
                        if(!ruleMatches(result,d,context))continue;
                        const at=start+Math.sign(p.minutes)*Math.min(Math.abs(limit-start),Math.floor(i/p.every)*Math.abs(p.minutes));
                        if(i++%p.every===0)example.push(ui().date(d)+" · "+asClock(at));
                        if(at===limit)break;
                    }
                }
                get("example").textContent=example.length?"Rule times — "+example.join(", "):"Choose a repeating schedule and start time.";
            }
            if(options.saved) {
                const comparison=get("comparison");
                const removed=one() ? 0 : (original.dates||[]).filter(d=>d.isIncluded && d.date>=first && !(rows.get(d.date)?.isIncluded??ruleMatches(result,d.date,context))).length;
                comparison.hidden=!changed||!removed;
                comparison.textContent=comparison.hidden?"":removed+(removed===1?" selected date will be removed.":" selected dates will be removed.");
            }
            if(changed) options.change?.(result);
        }
        let changed=false,undo=null,blank=0,pageKey="main",selection,month;
        const stage=options.stage||{};
        const form=holder.closest("form"),dialog=holder.closest("dialog");
        if(form) form.noValidate=true;
        const visibleRows=()=>[...rows.values()].filter(r=>r.isIncluded&&r.date>=first);
        if(options.date>=first && !specific && !rows.get(options.date)?.isIncluded && !ruleMatches(s,options.date,context)){
            rows.set(options.date,{date:options.date,isIncluded:true});changed=true;
        }
        function redraw(){changed=true;drawRows();notify();}
        function remove(item){
            undo=clone(item);get("undo").hidden=false;
            if(one()||ruleMatches(read(),item.date,context))rows.set(item.date,{...item,isIncluded:false});
            else rows.delete(item.date);
            redraw();
        }
        get("undo").hidden=true;
        get("undo").onclick=()=>{rows.set(undo.date,undo);get("undo").hidden=true;redraw();};
        function drawRows(){
            const data=one()?[rows.get(scopeDate)||{date:scopeDate,isIncluded:true}].filter(r=>r.isIncluded):
                visibleRows().sort((a,b)=>a.date.localeCompare(b.date));
            if(!one())for(let i=0;i<Math.max(blank,data.length?0:1);i++)data.push({date:"",isIncluded:true});
            const list=get("rows");
            list.replaceChildren();
            const draft=read();
            if(one()||sameProgression(draft))draft.clockSteps=original.clockSteps;
            for(let item of data){
                const row=list.insertRow();
                row.dataset.linkDate=item.date;
                const date=document.createElement("input");
                date.type="date";date.className="form-control";date.dataset.schedule="date";
                date.min=one()&&appointment?context.today:first;date.max=context.maxDate;
                date.value=one()&&moveTo?moveTo:item.date;date.disabled=!!one()&&!appointment;
                date.setAttribute("aria-label","Date");
                row.insertCell().append(date);
                const time=row.insertCell(),input=document.createElement("input"),end=document.createElement("input");
                const w=item.date?draft.times?.find(t=>t.weekday===weekday(item.date)):null;
                for(const el of [input,end]){
                    el.type="time";el.className="form-control";el.disabled=allDay()&&!one();
                    el.setAttribute("aria-label",(el===end?"End":"Start")+" "+item.date);
                }
                input.value=clock(item.overrideTime?item.time:item.date?timeOn(draft,item.date):draft.time)||inherited;
                end.value=clock(item.overrideTime?item.endTime:weekly()?w?.end:draft.endTime);
                if(appointment&&draft.progression&&!item.overrideTime&&input.value&&end.value&&draft.time)
                    end.value=asClock(1440+minutes(end.value)+minutes(input.value)-minutes(draft.time));
                time.append(input);if(appointment)time.append(end);
                if(allDay())time.hidden=true;
                if(appointment)end.setAttribute("aria-label","End time on "+(item.date||"selected date"));
                const del=document.createElement("button");
                del.type="button";del.className="btn btn-sm btn-outline-danger";del.dataset.removeLink="";del.textContent="×";
                const label=()=>del.setAttribute("aria-label","Remove "+(item.date||"empty date")+" "+input.value);
                label();row.insertCell().append(del);
                del.onclick=()=>{if(item.date)remove(item);else {blank=Math.max(0,blank-1);drawRows();}};
                date.oninput=()=>{
                    if(!date.value||!date.validity.valid)return;
                    if(one()&&appointment){
                        moveTo=date.value===scopeDate?null:date.value;
                        if(!allDay())input.oninput();
                        else {changed=true;notify();}
                        return;
                    }
                    if(rows.get(date.value)?.isIncluded&&item.date!==date.value){
                        get("error").textContent="That date is already selected.";date.value=item.date;return;
                    }
                    if(item.date&&item.date!==date.value){
                        if(ruleMatches(read(),item.date,context))rows.set(item.date,{...item,isIncluded:false});
                        else rows.delete(item.date);
                    }else if(!item.date)blank=Math.max(0,blank-1);
                    item={...item,date:date.value};rows.set(item.date,item);row.dataset.linkDate=item.date;
                    label();changed=true;notify();
                };
                date.onchange=()=>{
                    if(!date.value&&item.date&&!date.validity.badInput)remove(item);
                    else if(date.value&&!item.overrideTime&&!one()){
                        const schedule=read(),day=schedule.times?.find(t=>t.weekday===weekday(date.value));
                        input.value=timeOn(schedule,date.value)||inherited;
                        end.value=clock(weekly()?day?.end:schedule.endTime);
                        label();
                    }
                };
                input.oninput=end.oninput=()=>{
                    item={...item,overrideTime:true,time:input.value||null,endTime:end.value||null};
                    if(item.date)rows.set(item.date,item);
                    label();changed=true;notify();
                };
                if(item.overrideTime&&!one()){
                    const reset=document.createElement("button");reset.type="button";reset.className="btn btn-link btn-sm";
                    reset.textContent="Use default";reset.onclick=()=>{rows.set(item.date,{...item,overrideTime:false,time:null,endTime:null});redraw();};
                    time.append(reset);
                }
            }
            const exceptions=get("exceptions"),excluded=[...rows.values()].filter(r=>!r.isIncluded&&(one()?r.date===scopeDate:r.date>=first));
            exceptions.hidden=!excluded.length;
            exceptions.firstChild.textContent="Excluded dates ("+excluded.length+")";
            exceptions.lastChild.replaceChildren();
            for(const r of excluded){
                const b=document.createElement("button");b.type="button";b.className="btn btn-sm btn-link";
                b.textContent="Restore "+ui().date(r.date);b.onclick=()=>{rows.set(r.date,{...r,isIncluded:true});redraw();};
                exceptions.lastChild.append(b);
            }
        }
        function calendar(){
            get("month").textContent=new Date(month+"T12:00Z").toLocaleDateString("en-GB",{month:"long",year:"numeric",timeZone:"UTC"});
            const grid=get("grid");grid.replaceChildren();
            for(const day of ui().days){const label=document.createElement("small");label.textContent=day.slice(0,2);grid.append(label);}
            for(let i=0;i<weekday(month);i++)grid.append(document.createElement("span"));
            for(let d=month;d.slice(0,7)===month.slice(0,7);d=shifted(d,1)){
                const b=document.createElement("button"),date=d;
                b.type="button";b.textContent=Number(d.slice(-2));b.disabled=d<first||d>context.maxDate;
                b.dataset.day=d;b.className=context.holidays?.includes(d)?"holiday":context.workdays?.includes(d)?"workday":"";
                b.setAttribute("aria-label",ui().date(d)+" "+b.className);
                b.setAttribute("aria-pressed",selection.has(d));
                b.onclick=()=>{if(!selection.delete(date))selection.add(date);calendar();grid.querySelector('[data-day="'+date+'"]').focus();};
                grid.append(b);
            }
            get("prev").disabled=month<=first;
            get("next").disabled=month.slice(0,7)>=context.maxDate.slice(0,7);
            get("calendarDone").textContent="Use "+selection.size+" date"+(selection.size===1?"":"s")+" & return";
        }
        const monthOf=date=>date.slice(0,7)+"-01";
        get("prev").onclick=()=>{month=monthOf(shifted(month,-1));calendar();};
        get("next").onclick=()=>{month=monthOf(shifted(month,32));calendar();};
        get("calendar").onclick=()=>{
            selection=new Set(visibleRows().map(r=>r.date));month=monthOf([...selection].sort()[0]||first);
            calendar();show("calendar");
        };
        get("calendarDone").onclick=()=>{
            for(const r of visibleRows())if(!selection.has(r.date)){
                if(ruleMatches(read(),r.date,context))rows.set(r.date,{...r,isIncluded:false});else rows.delete(r.date);
                changed=true;
            }
            for(const date of selection)if(!rows.get(date)?.isIncluded){
                rows.set(date,{...rows.get(date),date,isIncluded:true});changed=true;
            }
            blank=0;get("undo").hidden=true;sync();show("main");
        };
        const linkFor=k=>holder.querySelector('[data-open="'+k+'"]');
        stage.summary=value=>{stage.current=value;linkFor("alerts").querySelector("small").textContent=value;};
        function sync(){
            get("calendar").hidden=get("add").hidden=linkFor("rulePage").hidden=get("series").hidden=!!one();
            linkFor("clocks").hidden=!!one()&&!timing;
            get("series").hidden=!!one()||allDay();
            if(appointment)get("allDay").parentElement.hidden=!!one();
            repeat.sync(get("repeat").checked&&!one());
            get("ruleStart").parentElement.hidden=!get("repeat").checked||!!one()||get("rule").querySelector("[data-field=repeat-pattern]").value==="interval";
            holder.querySelector(".assignment-dates h3").textContent=one()?"Date":get("repeat").checked?"Additional dates":"Dates";
            get("style").querySelector('[value="gradual"]').disabled=!get("repeat").checked;
            get("common").hidden=weekly();get("week").hidden=!weekly();get("progress").hidden=!gradual();
            showTiming();drawRows();notify();
        }
        let cancel;
        function show(key){
            if(dialog&&pageKey==="main")cancel=dialog._plannerCancel;
            pageKey=key;
            for(const panel of holder.querySelectorAll("[data-page]"))panel.hidden=panel.dataset.page!==key;
            if(dialog){
                dialog._plannerCancel=key==="main"?cancel:()=>show("main");
                form.querySelector(".dialog-actions").hidden=key!=="main";
                dialog.scrollTop=0;
            }
            holder.querySelector('[data-page="'+key+'"] :is(button,input,select):not([disabled])')?.focus({preventScroll:true});
        }
        for(const b of holder.querySelectorAll("[data-open]"))b.onclick=()=>show(b.dataset.open);
        get("back").onclick=()=>show("main");
        function valid(key){
            const error=get("error");
            error.textContent="";
            if(!one()&&key==="rulePage"&&get("repeat").checked){
                const rule=repeat.read(true);
                if(!rule||(!rule.intervalEvery&&(!get("ruleStart").value||!get("ruleStart").validity.valid))||!(rule.intervalEvery||rule.dayKind||rule.weekdayMask))error.textContent="Choose weekdays, a day category or a valid interval.";
            }
            if(!one()&&key==="clocks"&&gradual()){
                const p=read().progression;
                if(!get("time").value||!p.limit||!p.every||!p.minutes||!get("frequency").validity.valid||!get("minutes").validity.valid||
                    Math.sign(minutes(p.limit)-minutes(get("time").value))!==Math.sign(p.minutes))
                    error.textContent="Choose a start, a positive step and frequency, and a limit in the selected direction.";
            }
            if(key==="clocks"&&appointment&&!one()&&!allDay()){
                const value=read();
                const pairs=weekly()?value.times:[{start:value.time,end:value.endTime}];
                if(pairs.some(t=>!t.start||!t.end||t.start===t.end))
                    error.textContent="Choose different start and end times or select All day.";
            }
            if(key==="alerts")try{stage.collect?.();}catch(e){error.textContent=e.message;}
            return !error.textContent;
        }
        for(const k of ["alerts","clocks","rulePage"])get(k+"Done").onclick=()=>{
            if(!valid(k))return;
            if(k==="alerts")stage.summary(stage.value?(stage.value.action==="remove"?"Off":"Changes ready"):stage.current||"");
            sync();show("main");
        };
        get("add").onclick=()=>{
            blank=get("rows").querySelectorAll('input[type=date]').length-visibleRows().length+1;
            drawRows();get("rows").lastElementChild.querySelector("input").focus();
        };
        let anchor;
        get("repeat").addEventListener("change",()=>{
            const start=get("rule").querySelector("[data-field=interval-start]");
            if(get("repeat").checked&&!s.repeat){
                anchor=visibleRows().length===1?visibleRows()[0]:null;
                if(!anchor)return;
                rows.delete(anchor.date);
                get("ruleStart").value=start.value=anchor.date;
                if(anchor.overrideTime){
                    get("time").value=clock(anchor.time);
                    if(appointment)get("end").value=clock(anchor.endTime);
                }
            }else if(!get("repeat").checked&&anchor){
                rows.set(anchor.date,anchor);
                anchor=null;
            }
        });
        holder.addEventListener("change",event=>{
            if(timingPanel.contains(event.target)||get("rows").contains(event.target)||event.target===get("scope")) {
                if(event.target===get("scope"))sync();
                return;
            }
            if(event.target===get("ruleStart"))get("rule").querySelector("[data-field=interval-start]").value=event.target.value;
            if(event.target.matches("[data-field=interval-start]")&&event.target.value>=first)get("ruleStart").value=event.target.value;
            if(!get("repeat").checked&&get("style").value==="gradual")get("style").value="fixed";
            changed=true;sync();
        });
        holder.addEventListener("input",event=>{
            if(specific&&!one()&&rows.has(scopeDate)&&(event.target===get("time")||event.target.dataset.week===String(weekday(scopeDate))))
                Object.assign(rows.get(scopeDate),{overrideTime:false,time:null});
            if(event.target!==get("scope")&&!timingPanel.contains(event.target)&&!get("rows").contains(event.target)){changed=true;notify();}
        });
        sync();
        return {read,reminders:get("reminders"),get dirty(){return changed;},validate(){
            if(pageKey!=="main"){get(pageKey+"Done").click();return false;}
            for(const k of ["rulePage","clocks","alerts"])if(!valid(k)){show(k);return false;}
            for(const d of get("rows").querySelectorAll("input[type=date]")){
                if(!d.reportValidity())return false;
                if(appointment&&!allDay()&&d.value){
                    const [a,b]=d.closest("tr").querySelectorAll("input[type=time]");
                    if(!a.value||!b.value||a.value===b.value){get("error").textContent="Choose different start and end times.";a.focus();return false;}
                }
            }
            return true;
        }};
    }
    // Stage creation-page scheduling only after Save schedule. The page's Save changes still
    // publishes the whole item; Cancel/Escape use the shared unsaved-change guard.
    function editDraft(initial, context, options = {}) {
        const parent = ui().captureDialog();
        const close = () => parent ? parent.restore() : ui().close();
        let editor,reminderChoice;
        const stage={value:clone(options.reminder)};
        const dialog = ui().showDialog(options.title || "Scheduling",
            '<p>Changes return to your draft.</p><div data-assignment></div>',
            ui().cancel + '<button class="btn btn-primary" type="submit" data-entry-write>Done</button>', () => {
                if (!editor.validate()) return;
                if (editor.dirty) options.save?.(editor.read());
                options.stageReminder?.(stage.value);
                if (reminderChoice) options.chooseReminders?.(reminderChoice.checked);
                close();
            }, { local:true, onCancel:close });
        editor = mount(dialog.querySelector("[data-assignment]"), initial, context, {...options,stage});
        const holder=editor.reminders;
        if (options.sourceId) {
            window.PlannerReminders?.mount(holder,options.kind,options.sourceId,
                options.occurrence>=context.today ? options.occurrence : null,options.saved?.repeat || options.series,stage);
        } else {
            reminderChoice=window.PlannerReminders?.pending(holder,options.setupReminders,stage,options.kind,options.hasItems);
        }
        ui().guardDraft(dialog, ()=>[editor.read(),reminderChoice?.checked,stage.value], close);
        ui().focusDialog('[data-schedule="calendar"]');
        return dialog;
    }
    async function open(kind,id,options={}) {
        const [snapshot,context]=await Promise.all([ui().request("/Plans/Assignment?"+new URLSearchParams({kind,id})),ui().request("/Entries/Context")]);
        const parent=ui().captureDialog(),label=options.occurrence || snapshot.isScheduled || snapshot.schedule.repeat || snapshot.schedule.dates?.length ? "Edit schedule" : "Add to schedule";
        let editor,saved;
        const stage={};
        const cancel=()=>parent?parent.restore():ui().close();
        const dialog=ui().showDialog(label,'<p class="assignment-source">'+ui().escape(snapshot.title)+'</p><div data-assignment></div>',ui().cancel+'<button class="btn btn-primary" type="submit" data-entry-write>Save changes</button>',async()=>{
            if(!saved&&!editor.validate())return;
            if(!saved&&!editor.dirty&&!stage.value){cancel();return;}
            const finish=async result=>{ui().close();await options.after?.(result);};
            if(!saved&&editor.dirty){
                const schedule=editor.read();
                const ok=await ui().write("/Plans/SaveAssignment",{kind,id,version:snapshot.version,calendarVersion:snapshot.calendarVersion,schedule},result=>{saved=result||{};});
                if(!ok)return;
                if(stage.value&&schedule.moveTo&&stage.value.target===schedule.onlyOccurrence&&!stage.value.future){
                    stage.value.target=schedule.moveTo;
                    if(stage.value.date)stage.value.date=schedule.moveTo;
                }
            }
            if(stage.value){
                if(saved){
                    dialog.querySelector("[data-assignment]").inert=true;
                    dialog._plannerCancel=()=>finish(saved);
                }
                const ok=await ui().write("/Plans/UpdateReminder",stage.value,()=>finish(saved));
                if(!ok&&saved){
                    dialog.querySelector(".dialog-error").prepend("Schedule saved. Reminders could not be confirmed. ");
                    dialog.querySelector("[data-entry-write]").textContent="Retry reminders";
                }
            }else await finish(saved);
        },{onCancel:cancel});
        const series=snapshot.schedule.repeat||snapshot.isScheduled!==false&&(["R","T"].includes(snapshot.type)||snapshot.type==="A"&&(snapshot.isRecurring||snapshot.schedule.dates?.length>1));
        editor=mount(dialog.querySelector("[data-assignment]"),snapshot.schedule,context,{...options,stage,kind,type:snapshot.type,timing:snapshot.timing,series,saved:snapshot.schedule,completedThroughDate:snapshot.completedThroughDate});
        window.PlannerReminders?.mount(editor.reminders,kind,id,options.occurrence,series,stage);
        ui().guardDraft(dialog,()=>[editor.read(),stage.value],cancel);
    }
    return {mount,open,editDraft,scopePicker,fromEntry,describe,ruleMatches};
})();
