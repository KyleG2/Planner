// Reminder preferences are saved separately from schedule drafts.
window.PlannerReminders = (() => {
    const read = () => PlannerEntries.request("/Plans/Reminders");
    const update = body => PlannerEntries.request("/Plans/UpdateReminder",body);
    const decode = key => Uint8Array.from(atob(key.replaceAll("-","+").replaceAll("_","/")),c => c.charCodeAt(0));
    function needsHomeScreen() {
        const apple = /iPhone|iPad|iPod/.test(navigator.userAgent) ||
            (navigator.platform === "MacIntel" && navigator.maxTouchPoints > 1);
        return apple && !navigator.standalone && !matchMedia("(display-mode: standalone)").matches;
    }
    function setup(panel) {
        const toggle = panel.querySelector("[data-push-toggle]");
        const test = panel.querySelector("[data-push-test]");
        const privacy = panel.querySelector("#push-private");
        const status = panel.querySelector("[data-push-state]");
        const note = panel.querySelector("[data-push-feedback]");
        let sub, enabled, busy = false, revision = 0;

        async function refresh() {
            const mine = ++revision;
            toggle.hidden = test.hidden = true;
            enabled = false;
            try {
                const state = await read();
                if (mine !== revision) return;
                panel.querySelector("[data-push-privacy]").hidden = !state.enabled;
                if (!state.enabled) {
                    status.textContent = "Push reminders are disabled on this server.";
                    return;
                }
                privacy.checked = !!state.hideDetails;
                if (needsHomeScreen()) {
                    status.textContent = "Open Planner from your Home Screen to enable notifications.";
                    panel.querySelector("[data-push-ios]").open = true;
                    return;
                }
                if (!window.isSecureContext || !navigator.serviceWorker || !window.PushManager || !window.Notification) {
                    status.textContent = "Push unavailable here. Use a supported browser over HTTPS or localhost.";
                    return;
                }
                const registration = await navigator.serviceWorker.getRegistration("/");
                const subscription = await registration?.pushManager.getSubscription();
                if (mine !== revision) return;
                sub = subscription;
                enabled = !!sub && state.devices.includes(sub.endpoint);
                const blocked = Notification.permission === "denied";
                const ready = enabled && Notification.permission === "granted";
                toggle.hidden = blocked && !enabled;
                toggle.textContent = enabled ? "Disable on this browser" : "Enable on this browser";
                toggle.dataset.key = state.publicKey;
                test.hidden = !ready;
                status.textContent = blocked ? "Notifications are blocked. Allow them in your browser or device settings." :
                    ready ? "Notifications enabled on this browser." :
                    enabled ? "Permission has changed. Disable and enable again to reconnect." :
                    Notification.permission === "granted" ? "Permission granted. Enable this browser for your Planner account." :
                    "Notifications are off on this browser.";
            } catch {
                if (mine === revision) status.textContent = "Could not check notification settings. Reload to try again.";
            }
        }
        const device = action => ({action,endpoint:sub.endpoint,...sub.toJSON().keys});
        async function change(work) {
            if (busy) return;
            busy = true;
            revision++;
            toggle.disabled = test.disabled = privacy.disabled = true;
            note.textContent = "";
            try { note.textContent = await work(); }
            catch (error) { note.textContent = error.message || "Please try again."; }
            finally {
                await refresh();
                toggle.disabled = test.disabled = privacy.disabled = false;
                busy = false;
            }
        }
        toggle.onclick = () => change(async () => {
            if (enabled) {
                await update(device("unsubscribe"));
                await sub.unsubscribe();
                return "This browser has been disabled.";
            }
            if (await Notification.requestPermission() !== "granted")
                throw Error("Allow notifications in your browser settings to receive reminders.");
            await navigator.serviceWorker.register("/planner-push.js");
            const registration = await navigator.serviceWorker.ready;
            sub = await registration.pushManager.subscribe({
                userVisibleOnly:true,applicationServerKey:decode(toggle.dataset.key)
            });
            await update(device("subscribe"));
            return "Send a test to check how alerts appear.";
        });
        test.onclick = () => change(async () => {
            const result = await update(device("test"));
            if (!result.accepted) throw Error("Could not send the test. Check this browser’s subscription.");
            return "Test accepted by the push service. Check this device for a Planner test notification.";
        });
        privacy.onchange = () => change(async () => {
            const hideDetails = privacy.checked;
            try { await update({action:"privacy",hideDetails}); }
            catch (error) { privacy.checked = !hideDetails; throw error; }
            return hideDetails ? "Plan details hidden for future alerts." : "Plan details shown for future alerts.";
        });
        const recheck = () => { if (!busy && !document.hidden) refresh(); };
        document.addEventListener("visibilitychange",recheck);
        window.addEventListener("focus",recheck);
        refresh();
    }
    document.addEventListener("DOMContentLoaded", () => {
        const panel = document.querySelector("[data-push-settings]");
        if (panel) setup(panel);
        // Existing subscribers may never revisit Settings. Update only an existing worker.
        if (navigator.serviceWorker && window.Notification?.permission === "granted")
            navigator.serviceWorker.getRegistration("/").then(reg => reg?.update()).catch(()=>{});
    });

    const esc = value=>PlannerEntries.escape(value), formatDate = date=>PlannerEntries.date(date);
    const pad = n => String(n).padStart(2,"0");
    const clock = minute => pad(Math.floor(minute/60)%24)+":"+pad(minute%60)+(minute>=1440 ? " · day "+(1+Math.floor(minute/1440)) : "");

    function timing(holder, value, timed, allowClock, label) {
        const presets = [0,5,10,15,30,60];
        const select = document.createElement("select");
        select.className = "form-select";
        select.setAttribute("aria-label",label+" reminder timing");
        if (timed) {
            presets.forEach(n=>select.add(new Option(n ? n+" min before" : "At scheduled time",String(n))));
            select.add(new Option("Custom minutes before","custom"));
        }
        if (allowClock) select.add(new Option("Specific time","clock"));
        const advance = document.createElement("input");
        advance.className = "form-control";
        advance.inputMode = "numeric";
        advance.placeholder = "Minutes before";
        advance.setAttribute("aria-label",label+" minutes before");
        const time = document.createElement("input");
        time.type = "time";
        time.className = "form-control";
        time.setAttribute("aria-label",label+" notification time");
        holder.append(select,advance,time);
        time.value = value?.time?.slice(0,5) || "";
        if (value?.time || !timed) select.value = "clock";
        else if (value?.before != null && !presets.includes(value.before)) {
            advance.value = String(value.before);
            select.value = "custom";
        } else select.value = String(value?.before ?? 0);
        select.hidden = select.length === 1;
        function show() {
            advance.hidden = select.value !== "custom";
            time.hidden = select.value !== "clock";
        }
        select.onchange = show;
        show();
        return () => {
            if (select.value === "clock") {
                if (!time.value) { time.focus(); throw Error("Choose a specific time for "+label+"."); }
                return {time:time.value+":00",before:null};
            }
            const minutes = select.value === "custom" ? advance.value.trim() : select.value;
            if (!/^\d{1,4}$/.test(minutes) || Number(minutes)>1439) {
                advance.focus();
                throw Error("Enter 0–1,439 minutes before "+label+".");
            }
            return {time:null,before:Number(minutes)};
        };
    }

    function itemPicker(holder, plan, choices) {
        const rows = [], groups = new Map(), saved = new Map((choices || []).map(i=>[i.path,i]));
        holder.innerHTML = '<div class="reminder-line"><button type="button" class="btn btn-sm btn-outline-primary" data-all>Select all timed</button>'+
            '<button type="button" class="btn btn-sm btn-link" data-clear>Clear selection</button><span class="small"></span></div>';
        function refresh() {
            for (const {check,children} of groups.values()) {
                const count = children.filter(r=>r.check.checked).length;
                check.checked = count === children.length;
                check.indeterminate = count > 0 && !check.checked;
            }
            for (const row of rows) row.controls.hidden = !row.check.checked;
            holder.querySelector("span").textContent = rows.filter(r=>r.check.checked).length+" of "+rows.length+" selected";
        }
        for (const item of plan.items) {
            let container = holder;
            const ancestors = [];
            item.parents.forEach((name,index)=>{
                const path = item.path.split("/").slice(0,index+2).join("/");
                if (!groups.has(path)) {
                    const section = document.createElement("details");
                    section.open = true;
                    section.innerHTML = '<summary><label><input type="checkbox"> '+esc(name)+'</label></summary>';
                    const check = section.querySelector("input"), children = [];
                    check.onchange = () => { children.forEach(r=>r.check.checked=check.checked); refresh(); };
                    container.append(section);
                    groups.set(path,{section,check,children});
                }
                const group = groups.get(path);
                ancestors.push(group);
                container = group.section;
            });
            const row = document.createElement("div");
            row.className = "reminder-row";
            const timed = item.minute != null;
            const when = timed ? clock(item.minute) : item.after ? "Immediately after"+(item.afterDay ? " · day "+(item.afterDay+1) : "") : "No set time";
            row.innerHTML = '<label><input type="checkbox"> '+esc(item.title)+' <small>· '+when+
                (item.done ? " · Completed" : "")+'</small></label><div class="reminder-line"></div>';
            const check = row.querySelector("input"), controls = row.querySelector("div");
            const savedItem = saved.get(item.path);
            check.checked = !!savedItem;
            check.onchange = refresh;
            const read = timing(controls,savedItem,timed,true,item.title);
            const entry = {check,controls,item,read};
            rows.push(entry);
            ancestors.forEach(g=>g.children.push(entry));
            container.append(row);
        }
        holder.querySelector("[data-all]").onclick = () => {
            for (const row of rows) if (row.item.minute != null) row.check.checked = true;
            refresh();
        };
        holder.querySelector("[data-clear]").onclick = () => { rows.forEach(r=>r.check.checked=false); refresh(); };
        refresh();
        return () => rows.filter(r=>r.check.checked).map(r=>{
            try { return {path:r.item.path,...r.read()}; }
            catch (error) {
                for (let p=r.controls.closest("details");p;p=p.parentElement.closest("details")) p.open=true;
                r.controls.querySelector('input:not([hidden])')?.focus();
                throw error;
            }
        });
    }

    async function mount(holder,kind,id,date,repeat,stage=null) {
        const box = document.createElement("fieldset");
        box.className = "plan-reminder border-top mt-3 pt-3";
        holder.append(box);
        for (const name of ["change","input","click"]) box.addEventListener(name,e=>e.stopPropagation());
        box.addEventListener("keydown",e=>{ if (e.key==="Enter" && e.target.matches("input")) e.preventDefault(); });
        const identity = {kind,id:Number(id)};
        const editor = target => update({action:"editor",...identity,target});
        let state, plan, today, max;
        try {
            state = await read();
            if (!state.enabled) { box.textContent="Push reminders are unavailable."; return; }
            ({plan,today,max} = await editor(stage?.value?.target || date || null));
        } catch { box.textContent = "Reminder settings unavailable. Your schedule can still be edited."; return; }
        box.innerHTML = `<legend class="h6">Push reminders · UK time</legend>
            <div data-reminder-help class="small mb-2" hidden></div>
            <div class="reminder-line reminder-scope">
                <label>Occurrence<input type="date" class="form-control" data-origin></label>
                <label>Apply to<select class="form-select" data-scope>
                    <option value="default">All scheduled days</option>
                    <option value="one">This occurrence only</option>
                    <option value="future">This and future occurrences</option>
                </select></label>
            </div>
            <p class="small my-2" data-current></p>
            <details class="small mb-2"><summary>How reminders work</summary>
                <p data-scope-help class="my-1"></p>
                <p data-reload-note class="my-1">Changing date or scope reloads saved choices.</p>
                <p class="my-1">Preview uses the saved schedule. Alerts for this plan in the same minute are grouped.</p>
            </details>
            <label>Remind me about<select class="form-select" data-mode>
                <option value="whole">Whole plan</option>
                <option value="timed">Every timed item</option>
                <option value="selected">Selected items</option>
            </select></label>
            <p class="small my-2" data-explain></p>
            <div class="reminder-line" data-when></div>
            <div data-picker></div>
            <label class="mt-2"><input type="checkbox" data-start> Also remind me at plan start</label>
            <div class="reminder-line">
                <button type="button" class="btn btn-outline-primary" data-preview>Preview reminders</button>
                <button type="button" class="btn btn-primary" data-save>Save reminders</button>
                <button type="button" class="btn btn-outline-secondary" data-off>Turn off</button>
                <button type="button" class="btn btn-link" data-reset>Use inherited reminders</button>
            </div>
            <p role="status" class="small my-2"></p><div data-results hidden></div>`;
        const $ = selector=>box.querySelector(selector);
        const origin = $("[data-origin]"), scope = $("[data-scope]"), mode = $("[data-mode]"),
            start = $("[data-start]"), results = $("[data-results]"), status = $("[role=status]");
        origin.min=today;
        origin.max=max;
        origin.value=plan.origin;
        const rules = () => state.rules.filter(r=>r.kind===kind && r.id===Number(id));
        if (!repeat && !date && !rules().some(r=>r.date) && !plan.hasItems) {
            origin.parentElement.hidden = scope.parentElement.hidden = true;
            $("[data-reload-note]").remove();
        }
        if (!repeat && !rules().some(r=>r.future)) scope.querySelector('[value=future]').disabled=true;
        if (!plan.hasItems) {
            mode.length = 1;
            mode.parentElement.hidden=true;
        }
        if (!state.devices.length) {
            const help = $("[data-reminder-help]");
            help.hidden=false;
            help.innerHTML = (needsHomeScreen() ? "Open Planner from your Home Screen to receive alerts. " :
                "No browser is enabled for this account. ")+
                '<a href="/Settings#plan-reminders" target="_blank" rel="noopener">Set up notifications in Settings (new tab)</a>';
        }

        let readTiming, readItems, rule;
        function display() {
            const exact = rules().find(r=>r.date===plan.origin && !r.future);
            const series = rules().filter(r=>r.future && r.date<=plan.origin).sort((a,b)=>b.date.localeCompare(a.date))[0];
            const base = rules().find(r=>!r.date);
            rule = scope.value==="default" ? base : (scope.value==="one" && exact) || series || base;
            const off = !rule || (rule.mode==="whole" && !rule.time && rule.before==null);
            if(stage){
                const enabled=$("[data-enable]");
                enabled.checked=!off;
                stage.summary?.(off?"Off":"On");
            }
            mode.value = rule?.mode || "whole";
            start.checked = !!rule?.includeStart;
            $("[data-off]").disabled=off && !(scope.value==="default" && rules().some(r=>r.future));
            $("[data-reset]").hidden=!(scope.value==="one" ? exact : scope.value==="future" && series?.date===plan.origin);
            const info = scope.parentElement.hidden ? "Remind me on the scheduled day." :
                scope.value==="default" ? "Saving replaces series settings. One-day exceptions take priority." :
                scope.value==="future" ? "Replaces later series settings. One-day exceptions take priority." :
                exact ? "This day has its own settings." : "Using inherited settings.";
            const exception = exact && scope.value!=="one" ? " This date has a separate override." : "";
            $("[data-scope-help]").textContent=info;
            $("[data-current]").textContent = (off ? "Reminders off." : "Reminders on.")+exception+
                (!plan.scheduled ? " No saved occurrence on this date." : "");
            const when = $("[data-when]"), picker = $("[data-picker]");
            when.replaceChildren();
            picker.replaceChildren();
            readItems = null;
            function configure() {
                const whole=mode.value==="whole", selected=mode.value==="selected";
                const count=plan.items.filter(i=>i.minute!=null).length;
                $("[data-explain]").textContent = whole ? (plan.start==null ? "Choose a clock time on each scheduled day." :
                    "Plan starts at "+clock(plan.start)+". Choose a relative or specific time.") :
                    selected ? "Choose individual items or a group. Items without a scheduled time need a specific notification time." :
                    count+" timed · "+(plan.items.length-count)+" skipped. Untimed and ‘immediately after’ items are skipped. New timed items are included automatically.";
                start.parentElement.hidden=whole || plan.start==null;
                picker.hidden=!selected;
                when.hidden=selected;
                if (selected) readItems ??= itemPicker(picker,plan,rule?.items);
                else {
                    when.replaceChildren();
                    readTiming=timing(when,rule?.mode===mode.value ? rule : null,!whole || plan.start!=null,whole,whole ? "plan" : "each timed item");
                }
                invalidate();
            }
            mode.onchange=configure;
            configure();
        }
        function invalidate() {
            results.hidden=true;
            status.textContent="";
        }
        box.addEventListener("input",invalidate);
        box.addEventListener("change",invalidate);
        box.addEventListener("click",e=>{ if(e.target.closest("[data-clear],[data-all]")) invalidate(); });
        scope.onchange=display;
        function chooseScope() {
            scope.value = rules().some(r=>!r.future && r.date===plan.origin) ? "one" :
                rules().some(r=>r.future && r.date<=plan.origin) ? "future" : date && repeat ? "one" : "default";
            display();
        }
        origin.onchange=async () => {
            if (!origin.value || !origin.validity.valid) { origin.value=plan.origin; return; }
            box.disabled=true;
            try {
                plan=(await editor(origin.value)).plan;
                chooseScope();
            } catch (error) { origin.value=plan.origin; status.textContent=error.message; }
            finally { box.disabled=false; }
        };
        function preview(result) {
            const total=result.notices.length;
            status.textContent=formatDate(result.origin)+" · "+total+" notification"+(total===1?"":"s")+" · preview only"+
                (result.overridden ? ". Showing the existing one-day override. Choose This occurrence only to edit it." : "");
            results.hidden=false;
            results.replaceChildren();
            if (!total) {
                results.textContent=!result.scheduled ? "No saved occurrence on this date." : result.completed ?
                    "Already completed." : "No pending items with a reminder time.";
                return;
            }
            if (state.hideDetails) results.append("Details are hidden on your devices. This preview shows your plan.");
            for (const n of result.notices) {
                const line=document.createElement("div");
                line.className="reminder-row";
                line.innerHTML="<strong>"+formatDate(n.slot.slice(0,10))+" · "+esc(n.slot.slice(11,16))+
                    (n.past ? " · Past" : "")+"</strong><div>"+esc(n.title)+"</div><small>"+esc(n.body)+"</small>";
                results.append(line);
            }
        }
        function command(action){
            const body={action,...identity,target:plan.origin,date:scope.value==="default"?null:plan.origin,future:scope.value==="future"};
            if(action==="save"||action==="preview"){
                body.mode=mode.value;
                if(mode.value==="selected"){
                    body.items=readItems();
                    if(!body.items.length)throw Error("Select at least one item.");
                }else Object.assign(body,readTiming());
                if(mode.value!=="whole")body.includeStart=plan.start!=null&&start.checked;
            }
            return body;
        }
        if(stage){
            let touched=false;
            const enabled=document.createElement("input");
            enabled.type="checkbox";enabled.dataset.enable="";
            const label=document.createElement("label");
            label.append(enabled," Enable reminders");
            $("[data-current]").before(label);
            const mark=e=>{
                if(e.target===origin||e.target===scope)return;
                if(e.target!==enabled)enabled.checked=true;
                touched=true;
                $("[data-current]").textContent=enabled.checked?"Will turn on when saved.":"Will turn off when saved.";
            };
            box.addEventListener("input",mark);
            box.addEventListener("change",mark);
            box.addEventListener("click",e=>{if(e.target.closest("[data-clear],[data-all]"))mark(e);});
            stage.collect=()=>{if(touched){stage.value=command(enabled.checked?"save":"remove");touched=false;}};
            stage.clear=()=>{touched=false;enabled.checked=false;};
            $("[data-save]").remove();
            $("[data-off]").hidden=true;
            const resetDraft=()=>{touched=false;stage.value=null;};
            scope.addEventListener("change",resetDraft);
            origin.addEventListener("change",resetDraft);
        }
        for(const [key,action] of [["save","save"],["preview","preview"],["off","remove"],["reset","inherit"]]){
            if(stage&&key==="save")continue;
            $("[data-"+key+"]").onclick=async()=>{
                invalidate();
                try{
                    const body=command(action);
                    if(stage&&action!=="preview"){
                        stage.value=body;stage.clear();
                        status.textContent=action==="remove"?"Will turn off when saved.":"Will use inherited settings when saved.";
                        return;
                    }
                    box.disabled=true;
                    const response=await update(body);
                    if (action==="preview") {
                        preview(response);
                        status.scrollIntoView({block:"center"});
                    } else {
                        state=response;
                        display();
                        status.textContent="Reminder preferences saved.";
                        status.scrollIntoView({block:"nearest"});
                    }
                } catch (error) { status.textContent=error.message; }
                finally { box.disabled=false; }
            };
        }
        chooseScope();
        if(stage?.value){
            const pending=stage.value;
            scope.value=pending.future?"future":pending.date?"one":"default";
            if(pending.action==="save"){
                state.rules=state.rules.filter(r=>!(r.kind===kind&&r.id===Number(id)&&r.date===pending.date&&!!r.future===pending.future));
                state.rules.push(pending);
            }
            display();
            $("[data-enable]").checked=pending.action==="save";
            stage.summary?.("Changes ready");
        }
    }
    // A new plan has no addressable schedule until its first save succeeds.
    function pending(holder,checked=false,stage=null,kind="E",hasItems=false) {
        const option=document.createElement("div");
        option.className="plan-reminder border-top pt-3 mt-3";
        option.innerHTML='<h3 class="h6">Push reminders</h3><label><input type="checkbox" data-after-save> Set up reminders after saving this plan</label>';
        const toggle=option.querySelector("input");
        toggle.checked=checked;
        if(stage){
            const mode=document.createElement("select");
            mode.className="form-select my-2";mode.setAttribute("aria-label","New plan reminders");
            mode.add(new Option("Off","off"));
            mode.add(new Option("Whole plan","whole"));
            if(hasItems)mode.add(new Option("Every timed item","timed"));
            const when=document.createElement("div");when.className="reminder-line";
            option.querySelector("h3").after(mode,when);
            mode.value=stage.value?.mode||"off";
            let read;
            function configure(){
                when.replaceChildren();
                when.hidden=mode.value==="off";
                if(!when.hidden){
                    toggle.checked=false;
                    read=timing(when,stage.value,true,mode.value==="whole",mode.value==="whole"?"plan":"each timed item");
                }
            }
            mode.onchange=configure;
            toggle.onchange=()=>{if(toggle.checked){mode.value="off";configure();}};
            configure();
            stage.collect=()=>{
                stage.value=mode.value==="off"?null:{action:"save",kind,mode:mode.value,date:null,future:false,...read()};
            };
        }
        for (const event of ["input","change"]) option.addEventListener(event,e=>e.stopPropagation());
        holder.append(option);
        return toggle;
    }
    function afterSave(kind,id,repeat,done) {
        const close=()=>{PlannerEntries.close();done();};
        const dialog=PlannerEntries.showDialog("Plan saved",'<div data-new-reminders></div>',
            '<button type="button" class="btn btn-outline-secondary" data-entry-close>Done</button>',null,{onCancel:close});
        const holder=dialog.querySelector("[data-new-reminders]");
        mount(holder,kind,id,null,repeat).then(()=>{
            if (!holder.childElementCount) holder.textContent="Push reminders are disabled on this server.";
        });
    }
    return {mount,pending,afterSave,commit:update};
})();
