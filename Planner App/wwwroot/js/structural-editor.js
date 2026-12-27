// Private draft autosave is separate from explicit, atomic publication of a routine or list.
(() => {
    "use strict";
    const root=document.querySelector("#structural-editor");if(!root)return;
    const boot=JSON.parse(document.querySelector("#structural-bootstrap").textContent),$=s=>root.querySelector(s),ui=PlannerEntries;
    const token=$("[name=__RequestVerificationToken]").value,context={};
    let setupReminders=false,reminder;
    let row,doc,revision=0,saved=0,timer,running,blocked=false,publishing=false,leaving=false,clipboard;
    const status=text=>{$("#draft-status").textContent=text;$("#draft-status").hidden=!text;};
    const error=text=>{$("#draft-error").textContent=text;$("#draft-error").hidden=!text;};
    const node=(tag,cls,text)=>{const e=document.createElement(tag);if(cls)e.className=cls;if(text!=null)e.textContent=text;return e;};
    const cache=()=>"planner.structural."+row.id;
    const same=(a,b)=>JSON.stringify({...a,references:null,savedEntry:null})===JSON.stringify({...b,references:null,savedEntry:null});
    const inputs=()=>[...$("#draft-form").querySelectorAll("input,select,textarea")]
        .filter(i=>i.id && i.id.startsWith("draft-")).map(i=>[i.id,i.type==="checkbox"?i.checked:i.value]);
    function backup(){if(row)try{sessionStorage.setItem(cache(),JSON.stringify({version:row.version,document:doc,inputs:inputs()}));}catch{}}
    function clean(){try{sessionStorage.removeItem(cache());}catch{}}
    async function request(url,body){
        const response=await fetch(url,body===undefined?{cache:"no-store"}:{method:"POST",headers:{"Content-Type":"application/json",RequestVerificationToken:token},body:JSON.stringify(body)});
        let data;try{data=await response.json();}catch{}
        if(!response.ok||response.redirected||data===undefined){const failure=Error(data?.detail||"The draft outcome could not be confirmed. Reload to review its status; your input is retained in this tab.");failure.status=response.status;throw failure;}return data;
    }
    function controls(){
        const closed=!row||row.state!=="Open";
        $("#draft-download").disabled=!row;
        $("#draft-view-saved").hidden=!row?.sourceId || ["S","T"].includes(doc?.type);
        if(row?.sourceId)$("#draft-view-saved").href=(row.kind==="R"?"/Routines/Details/":"/Todos/Details/")+row.sourceId;
        $("#draft-publish").disabled=closed||blocked||publishing;$("#draft-cancel").disabled=closed||blocked||publishing;
        root.querySelectorAll("#draft-form input,#draft-form select,#draft-form textarea,#draft-form button").forEach(i=>{
            if(closed||blocked||publishing){if(i.dataset.draftDisabled===undefined)i.dataset.draftDisabled=String(i.disabled);i.disabled=true;}
            else if(i.dataset.draftDisabled!==undefined){i.disabled=i.dataset.draftDisabled==="true";delete i.dataset.draftDisabled;}
        });
    }
    function touch(){if(blocked||publishing)return;revision++;backup();status("Unsaved draft changes.");clearTimeout(timer);timer=setTimeout(flush,650);}
    async function flush(){
        clearTimeout(timer);if(blocked||!row||row.state!=="Open")return false;
        if(running){await running;return flush();}
        if(saved===revision)return true;
        const sent=revision,snapshot=structuredClone(doc);backup();status("Saving private draft…");
        running=(async()=>{
            try{row=await request("/Drafts/Save/"+row.id,{version:row.version,document:snapshot});doc.references=row.working.references||{};saved=sent;if(saved===revision && $("#draft-form").checkValidity())clean();status(saved===revision?"Draft saved. Choose Save changes to publish it.":"Saving newer draft changes…");return true;}
            catch(failure){error(failure.message);backup();$("#draft-conflict-help").hidden=failure.status!==409;if(!failure.status||failure.status>=500||[401,403,409].includes(failure.status))blocked=true;status("Draft save failed or is unconfirmed. Your input is retained.");controls();return false;}
        })();
        const success=await running;running=null;return success&&revision!==saved?flush():success;
    }
    function prompt(title,message,choices){
        return new Promise(resolve=>{
            const dialog=$("#draft-confirm");const opener=document.activeElement;dialog.replaceChildren();const form=node("form");form.method="dialog";
            const heading=node("h2",null,title);heading.id="draft-confirm-title";const buttons=node("div","dialog-actions");
            for(const [label,value]of choices){const button=node("button","btn "+(value==="discard"||label==="Discard changes"?"btn-danger":value==="save"||value==="accept"?"btn-primary":"btn-outline-secondary"),label);button.value=value;buttons.append(button);}
            form.append(heading,node("p",null,message),buttons);dialog.append(form);dialog.returnValue="";dialog.onclose=()=>{if(opener?.isConnected)opener.focus({preventScroll:true});resolve(dialog.returnValue);};dialog.showModal();
        });
    }
    const confirm=(title,message,label)=>prompt(title,message,[["Keep editing","cancel"],[label,"accept"]]).then(choice=>choice==="accept");
    function action(holder,label,run,disabled=false){const button=node("button","btn btn-sm btn-outline-secondary",label);button.type="button";button.disabled=disabled;button.onclick=run;holder.append(button);return button;}
    function field(holder, label, value, change, options = {}) {
        const wrap = node("label", "draft-field", label);
        const input = node(options.multiline ? "textarea" : "input", "form-control");
        input.id = options.id || "draft-field-" + crypto.randomUUID();
        if (options.multiline) input.rows = 1;
        else input.type = options.type || "text";
        input.value = value ?? "";
        for (const name of ["min", "max", "step", "maxLength", "required"]) {
            if (options[name] !== undefined) input[name] = options[name];
        }
        let before = input.value;
        input.onfocus = () => { before = input.value; };
        input.onkeydown = event => {
            if (event.isComposing) return;
            if (event.key === "Enter") { event.preventDefault(); input.blur(); }
            if (event.key === "Escape") {
                event.preventDefault();
                input.value = before;
                change(before);
                touch();
                input.blur();
            }
        };
        input.oninput = () => { change(input.value); touch(); };
        wrap.append(input);
        holder.append(wrap);
        return input;
    }
    function firstMinute(item) {
        if(item.start!=null)return item.start;
        if(item.kind==="Reference"){
            const source=doc.references?.[item.referenceId]?.root;
            return source ? firstMinute(source) : null;
        }
        for(const child of item.children||[]){
            const start=firstMinute(child);
            if(start!=null)return start;
        }
        return null;
    }
    const clockText=m=>m==null?"":String(Math.floor(m%1440/60)).padStart(2,"0")+":"+String(m%60).padStart(2,"0");
    function descendants(item){return (item.children||[]).flatMap(child=>[child,...descendants(child)]);}
    function draftTiming(){
        const root={start:doc.start,children:doc.nodes},items=descendants(root);
        const end=n=>Math.max(-1,...[n,...descendants(n)].map(c=>firstMinute(c)??-1));
        return {start:firstMinute(root),end:end(root),containers:items.filter(c=>c.kind==="Container"&&firstMinute(c)!=null&&/^[rc][0-9]+$/.test(c.key))
            .map(c=>({key:c.key,title:c.title,parents:items.filter(p=>p.kind==="Container"&&descendants(p).includes(c)).map(p=>p.key),start:firstMinute(c),end:end(c)}))};
    }
    const timeDisplays=new Map();
    function times(holder, target, key) {
        const box = node("div", "draft-time-fields");
        const dayLabel = node("label", "draft-field");
        const dayText = node("span", "visually-hidden", "Day for " + (target.title || target.kind));
        const day = node("select", "form-select");
        day.id = "draft-day-" + key;
        for (let number = 1; number <= 31; number++) {
            const option = node("option", null, number === 1 ? "Same day" : number === 2 ? "Next day" : "Day " + number);
            option.value = number;
            day.append(option);
        }
        day.value = Math.floor((firstMinute(target) || 0) / 1440) + 1;
        dayLabel.append(dayText, day);
        box.append(dayLabel);
        const time = field(box, "", target.start == null ? "" :
            String(Math.floor(target.start % 1440 / 60)).padStart(2, "0") + ":" + String(target.start % 60).padStart(2, "0"),
            apply, { type:"time", id:"draft-time-" + key });
        time.setAttribute("aria-label", "Time for " + (target.title || target.kind));
        const hint = node("span", "draft-time-hint");
        box.append(hint);
        function apply() {
            if (!time.checkValidity()) return;
            const old=firstMinute(target);
            const next=time.value ? (Number(day.value)-1)*1440 + Number(time.value.slice(0,2))*60 + Number(time.value.slice(3,5)) : null;
            if(target.kind==="Container" && old!=null && next!=null) {
                const delta=next-old;
                const moved=descendants(target).filter(c=>c.start!=null || c.kind==="Reference"&&firstMinute(c)!=null);
                if(moved.some(c=>firstMinute(c)+delta<0||firstMinute(c)+delta>=44640)){
                    error("Keep shifted steps within days 1–31.");timeDisplays.get(key)();return;
                }
                for(const child of moved)child.start=firstMinute(child)+delta;
            }
            target.start=next;
            for(const [id,refresh] of timeDisplays)if(id!==key)refresh();
            hint.textContent=next==null?"Any time":next>=1440?"Continues after midnight":"";
            if(row.kind==="R")updateSummary();
        }
        day.onchange = () => { apply(); touch(); };
        function refresh(){
            const minute=firstMinute(target);
            time.value=clockText(minute);
            day.value=Math.floor((minute||0)/1440)+1;
            hint.textContent=minute==null?"Any time":target.start==null?"From first timed item":minute>=1440?"Continues after midnight":"";
        }
        timeDisplays.set(key,refresh);refresh();
        holder.append(box);
    }
    // Share only a locator. The receiving tab reads the item from an owner-checked
    // draft and keeps the existing source-version guard through publication.
    const owner=document.body.dataset.plannerOwner;
    const clipboardKey="planner.structural.clipboard.v2."+owner;
    let localCopy;
    function updateClipboard(value) {
        clipboard=row?.kind==="R" && value?.type===doc.type ? value : null;
        root.querySelectorAll("[data-paste]").forEach(button=>button.hidden=!clipboard);
        root.querySelectorAll("[data-clear-copy]").forEach(button=>button.hidden=!clipboard);
    }
    function readClipboard(){
        try {updateClipboard(JSON.parse(localStorage.getItem(clipboardKey)));}
        catch {updateClipboard(null);}
    }
    window.addEventListener("storage",event=>{
        if(event.key===clipboardKey||event.key===null){localCopy=null;readClipboard();}
    });
    function clearClipboard(){
        try{localStorage.removeItem(clipboardKey);}catch{}
        localCopy=null;updateClipboard(null);status("Copied item cleared.");
    }
    async function copy(item){
        if(!await flush())return;
        const value={type:doc.type,id:row.id,version:row.version,key:item.key};
        localCopy=structuredClone(item);
        updateClipboard(value);
        try{
            localStorage.setItem(clipboardKey,JSON.stringify(value));
            status("Copied. Paste in a compatible routine in any tab.");
        }catch{status("Copied in this tab. Browser storage is unavailable.");}
    }
    async function paste(items){
        const choice=clipboard;
        if(!choice||blocked||publishing)return;
        try{
            let item=localCopy;
            if(!item){
                const source=await request("/Drafts/Data/"+encodeURIComponent(choice.id));
                if(clipboard!==choice||blocked||publishing)return;
                if(source.version!==choice.version || source.state!=="Open" || source.kind!=="R" || source.working.type!==doc.type)
                    throw Error("The source draft changed. Copy the item again.");
                item=descendants({children:source.working.nodes}).find(n=>n.key===choice.key);
            }
            if(!item)throw Error("The copied item is unavailable. Copy it again.");
            const copy=fresh(item);
            copy.copiedFromDraftId=choice.id;copy.copiedFromVersion=choice.version;
            items.push(copy);touch();render();
        }catch(failure){error(failure.message);}
    }
    function fresh(item){const result=structuredClone(item);result.key=(row.kind==="E"?"i":"n")+crypto.randomUUID();result.containerId=null;result.children=result.children.map(fresh);return result;}
    function add(items,kind,reference){const item={key:(row.kind==="E"?"i":"n")+crypto.randomUUID(),kind,title:reference?.name||"",referenceId:reference?.id||null,children:[],weight:0,sets:3,rest:60,start:null};items.push(item);touch();render();document.getElementById("draft-title-"+item.key)?.focus();}
    async function chooseReference(items, opener) {
        if (blocked || publishing) return;
        const parentCard = opener.closest("[data-draft-key]")?.dataset.draftKey;
        let sequence = 0, selected;
        const dialog = ui.showDialog("Add linked routine",
            '<div class="linked-routine-search"><label for="draft-reference-query" class="visually-hidden">Find a routine</label><input id="draft-reference-query" type="search" class="form-control" maxlength="150" placeholder="Find a routine"><button type="submit" class="btn btn-outline-secondary">Search</button></div><p id="draft-reference-status" class="small text-muted" role="status"></p><div id="draft-reference-results" role="radiogroup" aria-label="Saved routines"></div><nav id="draft-reference-pages" aria-label="Routine results pages"></nav>',
            ui.cancel + '<button type="button" class="btn btn-primary" data-link disabled>Add link to draft</button>',
            () => search(), { local:true, initialFocus:"#draft-reference-query" });
        const query = dialog.querySelector("#draft-reference-query"), results = dialog.querySelector("#draft-reference-results");
        const pages = dialog.querySelector("#draft-reference-pages"), link = dialog.querySelector("[data-link]");
        const message = dialog.querySelector("#draft-reference-status");
        function restoreFocus() {
            if (opener.isConnected) { opener.focus({ preventScroll:true }); return; }
            const parent = parentCard ? root.querySelector('[data-draft-key="' + CSS.escape(parentCard) + '"] .draft-children') : $("#draft-content");
            parent?.querySelector(":scope > .draft-node-actions [data-add-link]")?.focus({ preventScroll:true });
        }
        dialog.addEventListener("close", restoreFocus, { once:true });
        async function search(page = 1) {
            const mine = ++sequence;
            selected = null;
            link.disabled = true;
            results.replaceChildren();
            pages.replaceChildren();
            message.textContent = "Searching…";
            try {
                const data = await request("/Drafts/References?" + new URLSearchParams({ name:query.value, page }));
                if (mine !== sequence || !dialog.open) return;
                const eligible = data.items.filter(routine => routine.id !== row.sourceId && !items.some(item => item.referenceId === routine.id));
                for (const routine of eligible) {
                    const label = node("label", "linked-routine-choice"), radio = node("input", "form-check-input");
                    label.classList.add(routine.typeCode==="Gym" ? "routine-card--gym" : "routine-card--regular");
                    const text = node("span");
                    radio.type = "radio";
                    radio.name = "reference";
                    radio.value = routine.id;
                    radio.onchange = () => { selected = routine; link.disabled = false; };
                    text.append(node("strong", null, routine.name), node("small", "text-muted", routine.typeCode + " routine"));
                    label.append(radio, text);
                    results.append(label);
                }
                ui.pages(pages, data.pageNumber, data.totalPages, search);
                message.textContent = eligible.length ? "Choose a routine to add to this draft." : "No eligible routines on this page.";
            } catch (failure) {
                if (mine === sequence && dialog.open) message.textContent = failure.message;
            }
        }
        link.onclick = () => {
            if (!selected || blocked || publishing) return;
            add(items, "Reference", selected);
            ui.close();
            restoreFocus();
        };
        PlannerUi.liveSearch(query,()=>search(),()=>{sequence++;selected=null;link.disabled=true;});
        search();
    }
    function drawNodes(holder, items, depth = 0, parentKey = null) {
        const rows = node("div", "draft-rows");
        holder.append(rows);
        function move(from, to, direction) {
            if (blocked || publishing || from === to || to < 0 || to >= items.length) return;
            const [item] = items.splice(from, 1);
            items.splice(to, 0, item);
            touch();
            render();
            const card = root.querySelector('[data-draft-key="' + CSS.escape(item.key) + '"]');
            const control = direction && card.querySelector('[data-move="' + direction + '"]:not(:disabled)');
            (control || card).focus({ preventScroll:true });
            $("#draft-announcement").textContent = "Moved " + (item.title || item.kind) + " to " + (to+1) + " of " + items.length + ".";
        }
        PlannerTiming.drag(rows, () => [...rows.children], (card, index) =>
            move(items.findIndex(item => item.key === card.dataset.draftKey), index));
        items.forEach((item, index) => {
            const card = node("article", "draft-node"), heading = node("div", "draft-node-heading");
            const body = node("div", "draft-node-body"), buttons = node("div", "draft-node-actions");
            card.dataset.draftKey = item.key;
            card.dataset.sortKey = item.key;
            card.tabIndex = -1;
            const grip = node("span", "drag-handle", "⠿");
            grip.dataset.drag = "";
            grip.setAttribute("aria-hidden", "true");
            if (item.kind === "Reference") body.append(node("strong", "draft-linked-title", doc.references?.[item.referenceId]?.root.title || item.title));
            else {
                const input = field(body, "", item.title, value => item.title = value, {
                    maxLength:item.kind === "To-do" ? 300 : item.kind === "Exercise" ? 150 : 75,
                    required:true, id:"draft-title-" + item.key, multiline:item.kind !== "Exercise"
                });
                input.setAttribute("aria-label", item.kind === "Container" ? "Container name" : item.kind === "Exercise" ? "Exercise" : item.kind === "To-do" ? "To-do" : "Step");
                input.placeholder = input.getAttribute("aria-label");
            }
            const kind = node("span", "draft-item-kind", item.kind === "Reference" ? "Linked routine" : item.kind === "To-do" ? "To-do list item" : item.kind);
            kind.id = "draft-kind-" + item.key;
            body.append(kind);
            for (const direction of [-1, 1]) {
                const control = action(buttons, direction < 0 ? "↑" : "↓", () => move(index, index+direction, direction),
                    index+direction < 0 || index+direction >= items.length);
                control.dataset.move = direction;
                control.setAttribute("aria-label", direction < 0 ? "Move up" : "Move down");
                control.setAttribute("aria-describedby", "draft-title-" + item.key);
                if (item.kind === "Reference") control.setAttribute("aria-describedby", kind.id);
            }
            if (row.kind === "R") action(buttons, "Copy", () => copy(item)).classList.add("draft-copy");
            const scope = item.kind === "Reference" ? "Remove link" : row.kind === "E" ? "Remove from list" : "Remove from routine";
            const remove = action(buttons, "×", async () => {
                if (!await confirm(scope + "?", "The change takes effect when you save this draft.", scope)) return;
                items.splice(index, 1);
                const neighbour = items[Math.min(index, items.length-1)];
                touch();
                render();
                const parent = parentKey
                    ? root.querySelector('[data-draft-key="' + CSS.escape(parentKey) + '"] > .draft-children')
                    : $("#draft-content");
                const target = neighbour
                    ? root.querySelector('[data-draft-key="' + CSS.escape(neighbour.key) + '"]')
                    : parent?.querySelector(":scope > .draft-node-actions [data-add-item]");
                target?.focus({ preventScroll:true });
            });
            remove.classList.add("draft-remove");
            remove.setAttribute("aria-label", scope + " " + (item.title || item.kind));
            remove.title = scope;
            if (item.kind !== "Exercise" && doc.type !== "P") times(body, item, item.key);
            heading.append(grip, body, buttons);
            card.append(heading);
            if (item.kind === "Exercise") {
                const settings = node("div", "draft-exercise-fields");
                field(settings, "Weight (kg)", item.weight, value => item.weight = Number(value), { type:"number", min:0, max:999999.99, step:"0.01", required:true, id:"draft-weight-" + item.key });
                field(settings, "Sets", item.sets, value => item.sets = Number(value), { type:"number", min:1, max:2147483647, step:1, required:true, id:"draft-sets-" + item.key });
                field(settings, "Rest (seconds)", item.rest, value => item.rest = Number(value), { type:"number", min:0, max:2147483647, step:1, required:true, id:"draft-rest-" + item.key });
                card.append(settings);
            }
            if (item.kind === "Container") {
                const children = node("div", "draft-children");
                drawNodes(children, item.children, depth+1, item.key);
                addControls(children, item.children, depth+1);
                card.append(children);
            }
            rows.append(card);
        });
    }
    function addControls(holder, items, depth = 0) {
        const box = node("div", "draft-node-actions");
        const kind = row.kind === "E" ? "To-do" : doc.type === "Gym" ? "Exercise" : "Step";
        const tile = action(box, "+ Add " + kind.toLowerCase(), () => add(items, kind));
        tile.className = "editor-add-card draft-add-card" + (row.kind === "E" ? " draft-add-todo" : "");
        tile.dataset.addItem = "";
        if (row.kind === "R" && doc.type !== "Gym") {
            action(box, "+ Add container", () => add(items, "Container"), depth >= 30);
            action(box, "+ Add linked routine", event => chooseReference(items, event.currentTarget)).dataset.addLink = "";
        }
        if(row.kind==="R"){
            const pasteButton=action(box,"Paste copied item",()=>paste(items));
            pasteButton.dataset.paste="";pasteButton.hidden=!clipboard;
            if(!depth){
                const clear=action(box,"Clear copied item",clearClipboard);
                clear.dataset.clearCopy="";clear.hidden=!clipboard;
            }
        }
        holder.append(box);
    }
    function renderHeading(content) {
        const header = node("header", "routine-heading draft-heading");
        const text = node("div");
        const noun = row.kind === "R" ? "routine" : ui.names[doc.type].toLowerCase();
        const name = field(text, "", doc.title, value => {
            doc.title = value;
            if (doc.entry) doc.entry.title = value;
        }, { required: true, maxLength: 150, id: "draft-name" });
        name.setAttribute("aria-label", "Title");
        name.placeholder = "Title";
        name.classList.add("draft-title");
        const fieldWrap = name.parentElement;
        const heading = node("h1");
        const title = node("button", "editable-title");
        title.type = "button";
        const titleText = node("span");
        const pencil = $("#draft-title-pencil").content.querySelector(".pencil-icon").cloneNode(true);
        title.append(titleText, pencil);
        heading.append(title);
        text.prepend(heading);
        const titleError = node("small", "text-danger");
        titleError.setAttribute("role", "alert");
        text.append(titleError);
        function showTitle() {
            titleText.textContent = doc.title;
            title.setAttribute("aria-label", "Rename " + doc.title);
            heading.hidden = false;
            fieldWrap.hidden = true;
        }
        function editTitle() {
            fieldWrap.hidden = false;
            heading.hidden = true;
            name.focus();
            name.select();
        }
        title.onclick = editTitle;
        title.onkeydown = event => {
            if (event.key === "F2") { event.preventDefault(); editTitle(); }
        };
        name.addEventListener("blur", () => {
            if (!name.value.trim()) { titleError.textContent = "Enter a title."; return; }
            titleError.textContent = "";
            showTitle();
        });
        if (doc.title.trim()) showTitle();
        else heading.hidden = true;

        const options = node("div", "dropdown");
        const trigger = node("button", "icon-button root-menu-trigger", "…");
        trigger.type = "button";
        trigger.dataset.bsToggle = "dropdown";
        trigger.setAttribute("aria-label", (row.kind === "R" ? "Routine" : "To-do") + " options");
        trigger.setAttribute("aria-expanded", "false");
        const menu = node("ul", "dropdown-menu dropdown-menu-end");
        function appendOption(label, run, danger = false) {
            const item = node("li");
            const button = node("button", "dropdown-item" + (danger ? " text-danger delete-action" : ""), label);
            button.type = "button";
            button.onclick = () => {
                bootstrap.Dropdown.getOrCreateInstance(trigger).hide();
                run();
            };
            item.append(button);
            menu.append(item);
        }
        appendOption("Rename", editTitle);
        if (row.sourceId) appendOption("Delete or retire " + noun, () => removeSource(noun), true);
        else appendOption("Delete draft", () => discard(), true);
        options.append(trigger, menu);
        header.append(text, options);
        content.append(header);
    }
    let updateSummary=()=>{};
    function render(){
        timeDisplays.clear();
        const content=$("#draft-content");
        content.replaceChildren();
        if(row.state!=="Open"){content.append(node("p","alert alert-info",row.state==="Committed"?"These changes were saved.":"This draft was discarded."));if(row.resultId)action(content,"Open saved item",()=>location.href=resultUrl(row));controls();return;}
        renderHeading(content);
        if(row.kind==="R"||["O","R","P"].includes(doc.type)){drawNodes(content,doc.nodes);addControls(content,doc.nodes);}
        const section=node("section","draft-scheduling");section.dataset.scheduling="";
        const summary=node("p","small text-muted mb-0");summary.id="draft-schedule-summary";
        const label=doc.type==="P"?"Schedule reminders":"Schedule";
        const baseline=row.original.schedule || PlannerSchedule.fromEntry(row.original.entry);
        const initial=doc.schedule || (doc.entry?PlannerSchedule.fromEntry(doc.entry):{...baseline,time:doc.start==null?null:String(Math.floor(doc.start%1440/60)).padStart(2,"0")+":"+String(doc.start%60).padStart(2,"0")});
        const summaryText=value=>{summary.textContent=PlannerSchedule.describe(value);};
        updateSummary=()=>{
            const value=doc.schedule||initial;
            const start=row.kind==="R"?draftTiming().start:null;
            summaryText(value);
            if(start!=null&&!value.time&&value.sameTimeEveryDay!==false)
                summary.textContent+=" · Usual start "+clockText(start);
        };
        updateSummary();
        const occurrence=new URL(location.href).searchParams.get("date");
        const button=action(section,label,()=>PlannerSchedule.editDraft(doc.schedule || initial,context,{
            hasItems:row.kind==="R"||["O","R","P"].includes(doc.type),reminder,stageReminder:value=>{reminder=value;},timing:row.kind==="R"?draftTiming():null,setupReminders,chooseReminders:chosen=>{setupReminders=chosen;},
            kind:row.kind,sourceId:row.sourceId,title:doc.type==="P"?"Schedule reminders":"Scheduling",saved:row.sourceId?baseline:null,occurrence,
            series:row.kind==="R"?!!baseline.repeat:doc.savedEntry?.isScheduled&&["R","T"].includes(doc.type),
            completedThroughDate:doc.savedEntry?.completedThroughDate,
            save:value=>{doc.schedule=value;updateSummary();touch();}
        }));
        button.dataset.editSchedule="";button.setAttribute("aria-haspopup","dialog");button.setAttribute("aria-describedby",summary.id);
        section.append(summary);content.append(section);
        controls();
    }
    function resultUrl(result){
        const path=(result.kind==="R"?"/Routines/Details/":"/Todos/Details/")+result.resultId;
        const back=new URL($("#draft-back").href,location.origin);
        if (back.pathname.toLowerCase()===path.toLowerCase()) return back.pathname+back.search;
        return path+"?returnUrl="+encodeURIComponent(back.pathname+back.search);
    }
    async function removeSource(noun) {
        if (blocked || publishing || ui.busy || ui.blocked) return;
        publishing = true;
        controls();
        try {
            if (!await flush()) return;
            const assignment = await request("/Plans/Assignment?" + new URLSearchParams({ kind: row.kind, id: row.sourceId }));
            const view = new URL($("#draft-back").href);
            const destination = new URL(view.searchParams.get("returnUrl") || view.pathname + view.search, location.origin);
            const searchPath = row.kind === "R" ? "/Routines/Search" : "/Todos/Search";
            PlannerActions.retire(row.kind, row.sourceId, assignment.version, assignment.calendarVersion, assignment.title, () => {
                clean();
                leaving = true;
                location.href = destination.origin === location.origin && destination.pathname === searchPath
                    ? destination.pathname + destination.search : searchPath;
            }, noun, { id: row.id, version: row.version, assignment });
        } catch (failure) { error(failure.message); }
        finally { publishing = false; controls(); }
    }
    function recover(){
        let retained;try{retained=JSON.parse(sessionStorage.getItem(cache()));}catch{}
        $("#draft-local-recovery").hidden=!retained||row.state!=="Open";
        $("#draft-use-recovery").onclick=()=>{
            if(retained.version!==row.version&&!same(retained.document,doc)){error("The saved draft changed after this recovery copy. Review its text before replacing newer changes.");const text=[retained.document.title,...(retained.inputs||[]).map(([name,value])=>name+": "+value)].join("\n");$("#draft-local-recovery").append(node("pre","draft-recovery-text",text));return;}
            doc=retained.document;revision++;render();for(const [id,value]of retained.inputs||[]){const input=document.getElementById(id);if(input){if(input.type==="checkbox")input.checked=value;else input.value=value;}}$("#draft-local-recovery").hidden=true;backup();status("Retained input restored. Review it before publishing.");
        };
        $("#draft-drop-recovery").onclick=()=>{clean();$("#draft-local-recovery").hidden=true;};
    }
    async function publish(destination){
        if(blocked||publishing)return;
        const section=root.querySelector("[data-scheduling]");
        const name=$("#draft-name");
        if(!name.value.trim()) { name.parentElement.hidden=false;name.focus();error("Enter a title.");return; }
        if(!$("#draft-form").reportValidity()||!await flush())return;
        const changedRoutine = row.kind === "R" && !!row.sourceId && !same(doc, row.original);
        publishing=true;controls();status("Publishing all draft changes…");
        function committed(receipt){
            row=receipt;
            if(changedRoutine)window.PlannerDemoTour?.complete("routine");
            clean();leaving=true;
            const finish=()=>{location.href=destination||resultUrl(row);};
            if(reminder&&window.PlannerReminders)
                window.PlannerReminders.commit({...reminder,id:row.resultId||row.sourceId}).then(finish).catch(failure=>{
                    window.alert("Plan saved. Check reminder settings before retrying. "+failure.message);finish();
                });
            else if(setupReminders && row.resultId && window.PlannerReminders)
                window.PlannerReminders.afterSave(row.kind,row.resultId,!!doc.schedule?.repeat,finish);
            else finish();
        }
        try{committed(await request("/Drafts/Publish/"+row.id,{version:row.version}));}
        catch(failure){error(failure.message);section?.querySelector("button")?.focus({preventScroll:true});$("#draft-conflict-help").hidden=failure.status!==409;try{const receipt=await request("/Drafts/Data/"+row.id);if(receipt.state==="Committed"){committed(receipt);return;}if(receipt.version!==row.version)blocked=true;status("The definition was not published. Your draft is retained.");}catch{blocked=true;status("Publish outcome unconfirmed. Reload this draft to check its status before retrying or discarding.");}backup();}
        finally{publishing=false;controls();}
    }
    async function discard(destination,ask=true){
        if(blocked||publishing||ask&&!await confirm("Discard the whole editing session?","Unsaved names, structure, order and planned times will be discarded. The active definition is kept.","Discard changes"))return;
        clearTimeout(timer);if(running&&!await running)return;publishing=true;controls();
        try{row=await request("/Drafts/Discard/"+row.id,{version:row.version});clean();leaving=true;location.href=destination||$("#draft-back").href;}
        catch(failure){error(failure.message);blocked=true;backup();}finally{publishing=false;controls();}
    }
    $("#draft-form").onsubmit=event=>event.preventDefault();$("#draft-publish").onclick=()=>publish();$("#draft-cancel").onclick=()=>discard();
    $("#draft-resume").onclick=()=>{$("#draft-recovery").hidden=true;$("#draft-content h1:not([hidden]) button, .draft-heading label:not([hidden]) #draft-name")?.focus();};
    $("#draft-download").onclick=()=>{
        if(!row)return;backup();
        const url=URL.createObjectURL(new Blob([JSON.stringify({draft:row,working:doc,input:inputs()},null,2)],{type:"application/json"}));
        const link=document.createElement("a");link.href=url;link.download="Planner-draft-"+row.id+".json";link.click();setTimeout(()=>URL.revokeObjectURL(url),30000);
    };
    document.addEventListener("click",async event=>{
        const link=event.target.closest("a[href]");if(!link||link.hasAttribute("download")||leaving||event.defaultPrevented||event.ctrlKey||event.metaKey||link.target==="_blank"||!row||row.state!=="Open")return;
        if(!running&&revision===saved&&same(doc,row.original)){event.preventDefault();await discard(link.href,false);return;}
        event.preventDefault();if(publishing||blocked){error("Resolve the unconfirmed draft status before leaving. Your input is retained.");return;}
        const choice=await prompt("Save or discard this editing session?","Your private draft is recoverable, but its changes are not active until you publish them.",[["Stay","stay"],["Discard changes","discard"],["Save changes","save"]]);
        if(choice==="save")publish(link.href);if(choice==="discard")discard(link.href,false);
    });
    window.addEventListener("beforeunload",event=>{if(!leaving&&(publishing||running||revision!==saved||ui.busy)){backup();event.preventDefault();event.returnValue="";}});
    (async()=>{
        try{
            Object.assign(context,await request("/Entries/Context"));
            if(boot.id)row=await request("/Drafts/Data/"+boot.id);
            else{const key="planner.structural.begin."+boot.kind+"."+(boot.sourceId||boot.type||"new");const id=sessionStorage.getItem(key)||crypto.randomUUID();sessionStorage.setItem(key,id);row=await request("/Drafts/Begin",{id,kind:boot.kind,sourceId:boot.sourceId,type:boot.type,title:boot.title});sessionStorage.removeItem(key);$("#draft-recovery").hidden=same(row.original,row.working);}
            doc=structuredClone(row.working);readClipboard();
            const url=new URL(location.href);url.searchParams.set("id",row.id);url.searchParams.set("kind",row.kind);if(row.sourceId)url.searchParams.set("sourceId",row.sourceId);history.replaceState(null,"",url.pathname+url.search);
            render();recover();status("");
        }catch(failure){error(failure.message);status("The draft could not be opened.");blocked=true;controls();}
    })();
})();
