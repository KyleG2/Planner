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
        if (!rule.repeat) return false;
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
        return clock(exact?.overrideTime ? exact.time : s.sameTimeEveryDay!==false ? s.time : s.times?.find(t=>t.weekday===weekday(date))?.start);
    }
    function describe(s) {
        const dates=(s.dates||[]).filter(d=>d.isIncluded);
        const rule=s.repeat ? ui().describe({...s,isRecurring:true,isScheduled:true,type:"T"}) : "";
        return [rule,dates.length===1?ui().date(dates[0].date):dates.length?dates.length+" selected dates":"",clock(s.time)].filter(Boolean).join(" · ") || "Unscheduled";
    }
    function mount(holder,initial,context,options={}) {
        const original=clone(options.saved || initial),s=clone(initial),esc=ui().escape;
        holder.classList.add("assignment-editor");
        const startingDates=s.onlyOccurrence ? [...(original.dates||[]),...(s.dates||[])] : (s.dates||[]);
        const rows=new Map(startingDates.filter(d=>d.date>=context.today).map(d=>[d.date,{...d}]));
        const minEffective=options.completedThroughDate>=context.today ? shifted(options.completedThroughDate,1) : context.today;
        const get=name=>holder.querySelector('[data-schedule="'+name+'"]');
        const scopeDate=options.occurrence;
        const specific=scopeDate && options.series && scopeDate>=context.today && (!options.completedThroughDate || scopeDate>options.completedThroughDate);
        holder.innerHTML=(specific?'<label>Apply changes to<select class="form-select" data-schedule="scope"><option value="one">This occurrence</option><option value="series">This and future occurrences</option></select></label>':'')+
            '<div data-schedule="series"><label class="form-check"><input type="checkbox" class="form-check-input" data-schedule="repeat"> Repeat</label><div data-schedule="rule"></div>'+
            '<label class="form-check"><input type="checkbox" class="form-check-input" data-schedule="same"> Use the same times every day</label>'+
            '<label data-schedule="common">Time (optional)<input type="time" class="form-control" data-schedule="time"></label>'+
            '<div class="entry-fields" data-schedule="week"></div></div>'+
            '<section class="assignment-dates"><h3 class="h6">Selected dates</h3><div class="assignment-add-date"><label>Date<input type="date" class="form-control" data-schedule="date"></label><button type="button" class="btn btn-outline-secondary" data-schedule="add">Add date</button></div>'+
            '<p class="small text-muted" data-schedule="empty">No individual dates selected.</p><table class="assignment-date-table"><thead><tr><th scope="col">Date</th><th scope="col">Time scheduled</th><th scope="col"><span class="visually-hidden">Remove link</span></th></tr></thead><tbody data-schedule="rows"></tbody></table></section>'+
            '<p class="small" data-schedule="preview"></p><p class="small" data-schedule="comparison" hidden></p><p class="text-danger" role="alert" data-schedule="error"></p>';
        if (specific) get("scope").value=(s.onlyOccurrence || !s.effectiveFrom) ? "one" : "series";
        get("date").min=context.today; get("date").max=context.maxDate;
        get("date").value=[options.date,scopeDate,context.today].find(date=>date>=context.today && date<=context.maxDate);
        get("repeat").checked=!!s.repeat; get("same").checked=s.sameTimeEveryDay!==false;
        get("time").value=clock(s.time);
        get("week").innerHTML=ui().days.map((day,i)=>'<label>'+day+'<input class="form-control" type="time" data-week="'+i+'" value="'+esc(clock(s.times?.find(t=>t.weekday===i)?.start))+'"></label>').join("");
        const repeat=ui().mountRecurrence(get("rule"),s,context);
        const one=()=>specific && get("scope").value==="one";
        function read() {
            const repeating=get("repeat").checked;
            const rule=repeat.read(true,true)||{};
            const baselineDates=[...rows.values()].sort((a,b)=>a.date.localeCompare(b.date));
            if (one()) {
                const row=rows.get(scopeDate);
                return {...original,onlyOccurrence:scopeDate,effectiveFrom:scopeDate,dates:[{
                    date:scopeDate,isIncluded:row?.isIncluded??true,overrideTime:true,
                    time:row?.overrideTime?row.time:(timeOn(original,scopeDate)||null)
                }]};
            }
            return {...(repeating?rule:{}),repeat:repeating,sameTimeEveryDay:get("same").checked,time:get("same").checked?get("time").value||null:null,
                times:get("same").checked?[]:[...holder.querySelectorAll("[data-week]")].map(input=>({weekday:Number(input.dataset.week),start:input.value||null})),
                dates:baselineDates,effectiveFrom:specific?scopeDate:(s.effectiveFrom|| (minEffective!==context.today?minEffective:null)),onlyOccurrence:null};
        }
        function notify() {
            const result=read();
            get("error").textContent="";
            const first=result.effectiveFrom||context.today;
            const dates=[];
            if(one()) { if(result.dates[0].isIncluded) dates.push(scopeDate); }
            else {
                for(let date=first;date<=context.maxDate;date=shifted(date,1)) {
                    if(rows.get(date)?.isIncluded ?? ruleMatches(result,date,context)) dates.push(date);
                }
            }
            get("preview").textContent=dates.length ? dates.length+" occurrence"+(dates.length===1?"":"s")+" through "+ui().date(context.maxDate)+". "+dates.slice(0,5).map(ui().date).join(", ")+(dates.length>5?" …":"") : "Unscheduled";
            if(options.saved) {
                const comparison=get("comparison");
                const added=one()?0:dates.filter(d=>!(original.dates?.find(row=>row.date===d)?.isIncluded??ruleMatches(original,d,context))).length;
                const exceptions=result.dates.filter(d=>d.date>=first&&(!d.isIncluded||d.overrideTime)).length;
                comparison.textContent="Saved: "+describe(original)+". Proposed: "+describe(result)+". Applies from "+ui().date(first)+
                    ". "+(one()?"Only this date changes.":dates.length+" future occurrences, "+added+" new. "+exceptions+" explicit exceptions in the proposed schedule.");
                comparison.hidden=!changed;
            }
            if(changed) options.change?.(result);
        }
        function drawRows() {
            const data=one()?[rows.get(scopeDate)||{date:scopeDate,isIncluded:true,time:timeOn(original,scopeDate),overrideTime:true}]:
                [...rows.values()].sort((a,b)=>a.date.localeCompare(b.date));
            get("rows").replaceChildren();
            get("empty").hidden=data.length>0;
            get("rows").closest("table").hidden=!data.length;
            for(const item of data) {
                const row=document.createElement("tr"),label=ui().date(item.date);
                row.dataset.linkDate=item.date;
                const date=document.createElement("th");date.scope="row";date.textContent=label;
                const time=document.createElement("td"),input=document.createElement("input");
                input.type="time";input.value=clock(item.overrideTime?item.time:timeOn(read(),item.date));
                input.className="form-control";input.setAttribute("aria-label","Time on "+label);
                input.disabled=!item.isIncluded;
                input.oninput=()=>{rows.set(item.date,{...item,overrideTime:true,time:input.value||null}); changed=true;notify();};
                const hint=document.createElement("small");hint.textContent=!item.isIncluded?"Excluded":input.value?"":"Any time";
                input.addEventListener("input",()=>{
                    hint.textContent=input.value?"":"Any time";
                    remove.setAttribute("aria-label",remove.textContent+" "+label+", "+(input.value||"Any time"));
                });
                time.append(input,hint);
                if(item.overrideTime && item.isIncluded && !one()){
                    const reset=document.createElement("button");
                    reset.type="button";reset.className="btn btn-sm btn-link";reset.textContent="Use default time";
                    reset.onclick=()=>{
                        rows.set(item.date,{...item,overrideTime:false,time:null});changed=true;drawRows();notify();
                        get("rows").querySelector('[data-link-date="'+item.date+'"] input').focus({preventScroll:true});
                    };
                    time.append(reset);
                }
                const cell=document.createElement("td"),remove=document.createElement("button");
                remove.type="button";remove.dataset.removeLink="";remove.className="btn btn-sm btn-outline-danger";remove.textContent=item.isIncluded?"Remove link":"Restore link";
                remove.setAttribute("aria-label",remove.textContent+" "+label+", "+(input.value||"Any time"));
                remove.onclick=()=>{
                    if(item.isIncluded && !one() && !ruleMatches(read(),item.date,context)) rows.delete(item.date);
                    else rows.set(item.date,{...item,isIncluded:!item.isIncluded});
                    changed=true;drawRows();notify();
                    const same=get("rows").querySelector('[data-link-date="'+item.date+'"] [data-remove-link]');
                    (same||get("date")).focus({preventScroll:true});
                };
                cell.append(remove);row.append(date,time,cell);get("rows").append(row);
            }
        }
        let changed=false;
        function sync() {
            get("series").hidden=!!one(); get("date").closest(".assignment-add-date").hidden=!!one();get("date").disabled=!!one();
            repeat.sync(get("repeat").checked&&!one());
            get("common").hidden=!get("same").checked;get("week").hidden=get("same").checked;
            drawRows();notify();
        }
        get("add").onclick=()=>{
            const date=get("date");
            if(!date.value||!date.reportValidity())return;
            rows.set(date.value,{...rows.get(date.value),date:date.value,isIncluded:true});
            changed=true;drawRows();notify();
            get("rows").querySelector('[data-link-date="'+date.value+'"] input').focus({preventScroll:true});
        };
        holder.addEventListener("change",event=>{
            if(event.target===get("date") || get("rows").contains(event.target)) return;
            changed=true;sync();
        });
        holder.addEventListener("input",event=>{
            if(event.target.matches('[type="time"],[type="number"],[data-field="interval-start"]') && !get("rows").contains(event.target)){
                changed=true;notify();
            }
        });
        sync();
        return {read,get dirty(){return changed;},validate(){
            if (!one() && get("repeat").checked && !repeat.read(false)) { get("error").textContent="Choose the repeat rule before saving.";return false; }
            return true;
        }};
    }
    // Stage creation-page scheduling only after Save schedule. The page's Save changes still
    // publishes the whole item; Cancel/Escape use the shared unsaved-change guard.
    function editDraft(initial, context, options = {}) {
        const parent = ui().captureDialog();
        const close = () => parent ? parent.restore() : ui().close();
        let editor;
        const dialog = ui().showDialog(options.title || "Scheduling",
            '<p>Save this schedule to your draft. Use Save changes when the item is ready.</p><div data-assignment></div>',
            ui().cancel + '<button class="btn btn-primary" type="submit" data-entry-write>Save schedule</button>', () => {
                if (!editor.validate() || !dialog.querySelector("form").reportValidity()) return;
                if (editor.dirty) options.save?.(editor.read());
                close();
            }, { local:true, onCancel:close });
        editor = mount(dialog.querySelector("[data-assignment]"), initial, context, options);
        ui().guardDraft(dialog, editor.read, close);
        ui().focusDialog('[data-schedule="repeat"]');
        return dialog;
    }
    async function open(kind,id,options={}) {
        const [snapshot,context]=await Promise.all([ui().request("/Plans/Assignment?"+new URLSearchParams({kind,id})),ui().request("/Entries/Context")]);
        const parent=ui().captureDialog(),label=snapshot.type==="P"?"Schedule reminders":"Add to schedule";
        let editor;
        const dialog=ui().showDialog(label,'<p class="assignment-source">'+ui().escape(snapshot.title)+'</p><div data-assignment></div>',ui().cancel+'<button class="btn btn-primary" type="submit" data-entry-write>Save schedule</button>',()=>{
            if(!editor.validate())return;
            if(!editor.dirty){ui().close();return;}
            ui().write("/Plans/SaveAssignment",{kind,id,version:snapshot.version,calendarVersion:snapshot.calendarVersion,schedule:editor.read()},async result=>{ui().close();await options.after?.(result);});
        },{onCancel:()=>parent?parent.restore():ui().close()});
        editor=mount(dialog.querySelector("[data-assignment]"),snapshot.schedule,context,{...options,series:snapshot.isScheduled !== false && ["R","T"].includes(snapshot.type),saved:snapshot.schedule,completedThroughDate:snapshot.completedThroughDate});
        ui().guardDraft(dialog,editor.read,()=>parent?parent.restore():ui().close());
    }
    return {mount,open,editDraft,fromEntry,describe,ruleMatches};
})();
