// Planner App/wwwroot/js/todos.js
// To-do creation, library search and occurrence/template detail views. Uses PlannerEntries to build
// forms and send versioned actions; the server decides completion locks and returns occurrence-
// specific checks.

(() => {
    "use strict";
    const root = document.querySelector("#todos-app"); if (!root) return;
    const ui = PlannerEntries, initial = JSON.parse(document.querySelector("#todos-data").textContent), $ = selector => root.querySelector(selector), esc = ui.escape;
    if (root.dataset.mode === "create") {
        const context = initial, holder = $("#todo-create-content"), draftKey = "planner.todo.create";
        let creationToken = crypto.randomUUID(), draft, form, dirty = false, baseline, leaving = false, recovering = false;
        const isDirty = () => !!$("#todo-create-form") && (recovering || ui.draftSnapshot($("#todo-definition"), () => form.read(false,true)) !== baseline);
        function leaveDraft(next) {
            if (ui.busy) return;
            if (!isDirty()) { next(); return; }
            const prompt = ui.confirm("Discard unsaved changes?", ui.blocked
                ? "This save is unconfirmed. Your recovery copy will remain in this tab. Leave to review it later, or keep editing."
                : "Keep editing to finish this to-do, or discard your unsaved draft.",
                () => { ui.close(); next(); }, "Discard changes",true,{local:true,onCancel:() => ui.close()});
            prompt.querySelector("[data-entry-close]").textContent = "Keep editing";
        }
        function resetDraft() {
            if (ui.blocked) { ui.error("Reload to review your unconfirmed save. Its recovery copy has been kept."); return; }
            dirty = false; recovering = false; draft = null; creationToken = crypto.randomUUID();
            try { sessionStorage.removeItem(draftKey); } catch {}
            choose();
        }
        document.addEventListener("click", event => {
            const link = event.target.closest("a[href]");
            if (!link || event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey ||
                link.hasAttribute("download") || link.target && link.target !== "_self" || link.getAttribute("href").startsWith("#")) return;
            if (!isDirty() && !ui.busy) return;
            event.preventDefault();
            leaveDraft(() => { leaving = true; location.href = link.href; });
        });
        try { draft = JSON.parse(sessionStorage.getItem(draftKey)); } catch { }
        function backToTypes(event) {
            if (ui.busy || ui.blocked) { event.preventDefault(); return; }
            event.preventDefault(); leaveDraft(resetDraft);
        }
        function setBack(types) {
            const back = $("#todo-create-back"); back.href = types ? "/Todos/Create" : "/Todos/Search";
            back.textContent = types ? "← Create a to-do" : "← Search to-dos";
            back.onclick = types ? backToTypes : null;
        }
        function choose() {
            setBack(false);
            const choices=[['S','Single to-do','One action, once or recurring.','single'],['O','To-do list','A checklist, once or recurring, or kept for later reuse.','list'],['P','Permanent list','An ongoing checklist with shared progress.','permanent']];
            holder.innerHTML='<h1>Create a to-do</h1><div class="workout-start-options">'+choices.map(([kind,title,description,help])=>`<div class="todo-type-choice"><button type="button" class="workout-start-card" data-kind="${kind}"><h2>${title}</h2><p>${description}</p><span class="action-link">Create ${title.toLowerCase()} →</span></button><button type="button" data-planner-help="${help}" aria-label="Explain ${title.toLowerCase()}">?</button></div>`).join('')+'</div>';
            holder.querySelectorAll('[data-kind]').forEach(b=>b.onclick=()=>edit(b.dataset.kind));
        }
        // Mount the selected creation type in the shared form; an optional recovered definition
        // fills the same controls without changing its stable checklist identities.
        function edit(type, definition = null) {
            if(!definition){location.href="/Drafts/Edit?"+new URLSearchParams({kind:"E",type,returnUrl:"/Todos/Create"});return;}
            setBack(true);
            dirty = false; recovering = !!definition;
            holder.innerHTML = `<p class="eyebrow mt-4">${esc(ui.names[type])}</p><h1>${type === "S" ? "What needs doing?" : "Make your list"}</h1><form id="todo-create-form"><div id="todo-definition"></div><div class="entry-form-actions"><button class="btn btn-outline-secondary" type="button" id="todo-create-cancel">Cancel</button><button class="btn btn-primary" type="submit" data-entry-write>Save</button></div></form>`;
            form = ui.mountForm($("#todo-definition"), definition || ui.blank(type, context), context);
            baseline = ui.draftSnapshot($("#todo-definition"), () => form.read(false,true));
            $("#todo-create-form").oninput = () => dirty = true;
            $("#todo-create-form").onchange = () => dirty = true;
            $("#todo-create-form").onsubmit = event => { event.preventDefault(); save(false); };
            $("#todo-create-cancel").onclick = () => leaveDraft(resetDraft);
        }
        // The creation token survives uncertain writes. A reusable list can be saved without
        // assigning calendar days.
        async function save(unassigned) {
            const definition = form.read(unassigned); if (!definition) return;
            const body = { creationToken, calendarVersion: context.calendarVersion, definition };
            try { sessionStorage.setItem(draftKey, JSON.stringify(body)); } catch { }
            await ui.write("/Entries/Save", body, async result => {
                dirty = false; recovering = false; try { sessionStorage.removeItem(draftKey); } catch { }
                let view; try { view = await ui.request(`/Entries/Data/${result.id}`); } catch { }
                const target = definition.type !== "P" && (view?.nextDate || definition.date);
                setBack(false);
                holder.innerHTML = `<div class="todo-success"><span class="todo-success-tick" aria-hidden="true">✓</span><p class="eyebrow">Saved</p><h1>${esc(definition.title)}</h1><p>What would you like to do next?</p><div class="todo-success-actions"><a class="btn btn-primary" href="/Todos/Create?type=${definition.type}">Create another ${esc(ui.names[definition.type].toLowerCase())}</a><a class="btn btn-outline-secondary" href="/Todos/Create">Make another type of to-do</a><a class="btn btn-outline-primary" href="${target ? `/Schedule/Day?date=${target}` : `/Todos/Details/${result.id}`}">${target ? `Go to ${ui.date(target)}` : "Open your new list"}</a></div></div>`;
            });
        }
        if (draft?.definition && ["S", "T", "O", "R", "P"].includes(draft.definition.type)) { creationToken = draft.creationToken; edit(draft.definition.type, draft.definition); ui.error("An unconfirmed draft from this tab has been restored. Save checks the same creation request, so it will not make a duplicate."); }
        else if (root.dataset.type) edit(root.dataset.type); else choose();
        window.addEventListener("beforeunload", event => { if (!leaving && (isDirty() || ui.busy)) { event.preventDefault(); event.returnValue = ""; } });
        return;
    }
    if (root.dataset.mode === "search") {
        const query = new URLSearchParams(location.search); let sequence = 0;
        for (const name of ["name", "type", "start", "end"]) $(`#todo-search-${name}`).value = (name === "type" ? ({S:"single",T:"single",O:"list",R:"list",P:"permanent"}[query.get(name)] || query.get(name)) : query.get(name)) || "";
        $("#todo-search-active").checked = query.get("active") !== "false";
        $("#todo-search-sort").value = query.get("sort") || "modified";
        $("#todo-date-mode").value = query.has("end") ? "range" : "single";
        function dateMode() { const range = $("#todo-date-mode").value === "range"; $("#todo-end-field").hidden = !range; $("#todo-search-end").disabled = !range; $("#todo-date-label").textContent = range ? "Start date" : "Date"; }
        dateMode(); $("#todo-date-mode").onchange = dateMode;
        $("#todo-search-start").onchange = () => $("#todo-search-end").min = $("#todo-search-start").value;
        for (const name of ["start", "end"]) $(`#todo-search-${name}`).max = initial.context.maxDate;
        // Read search filters only when loading results, keeping the submitted scope/page contract
        // consistent with entry search.
        function parameters(page) {
            const params = new URLSearchParams(new FormData($("#todo-search-form"))); params.set("active", $("#todo-search-active").checked); params.set("page", page);
            for (const [key, value] of [...params]) if (!value) params.delete(key); return params;
        }
        const grid = $("#todo-search-results");
        const status = $("#todo-search-status");
        let library;
        function render(result) {
            grid.innerHTML = cards(result) || '<p class="schedule-empty">No matching to-dos. Try clearing your filters.</p>';
            const submitted = new URLSearchParams(location.search);
            library = PlannerLibrary(grid, status, $("#todo-search-pages"), result, async page => {
                const params = new URLSearchParams(submitted);
                params.set("page",page);
                const next = await ui.request("/Entries/Search?" + params);
                if (next.pageNumber !== page) throw Error("Results changed. Search again.");
                return cards(next);
            });
        }
        function cards(result) {
            return result.items.map(entry => `<a class="routine-card routine-card-link todo-card todo-card-${entry.type} ${entry.isActive ? "" : "entry-inactive"}" href="/Todos/Details/${entry.id}${entry.date && ["R","T"].includes(entry.type) ? `?date=${entry.date}&` : "?"}returnUrl=${encodeURIComponent(location.pathname + location.search)}"><span class="routine-type">${esc(ui.names[entry.type])}</span><h2 title="${esc(entry.title)}">${esc(entry.title)}</h2><p class="routine-card-date">${entry.type === "P" ? "Permanent" : entry.isScheduled ? ui.date(entry.date) + (entry.time ? ` · ${ui.time(entry.time)}` : "") : "Not scheduled"}</p><span class="entry-status">${entry.isActive ? "" : "Inactive"}</span></a>`).join("");
        }
        async function load(page = 1) {
            const mine = ++sequence, params = parameters(page);
            ui.error("");
            try {
                const result = await ui.request("/Entries/Search?" + params);
                if (mine !== sequence) return;
                library.dispose();
                history.replaceState(null, "", "/Todos/Search?" + params);
                render(result);
            } catch (error) { if (mine === sequence) ui.error(error.message); }
        }
        $("#todo-search-form").onsubmit = event => { event.preventDefault(); load(); };
        const form=$("#todo-search-form");
        const cancel=PlannerUi.liveSearch($("#todo-search-name"),()=>load(),()=>sequence++);
        form.addEventListener("change",event=>{
            if(event.target.id==="todo-search-name")return;
            cancel();if(form.checkValidity())load();
        });
        render(initial);
        return;
    }
    let view = initial;
    // Existing autosave may finish; explicit time/title drafts must be resolved deliberately.
    $("#todo-print").onclick = () => {
        if (ui.busy || ui.blocked || PlannerInlineTiming.blocked) {
            ui.error("Resolve the unconfirmed change or reload before printing saved content."); return;
        }
        if (PlannerInlineTiming.dirty || holder.querySelector("[data-todo-title] input") || document.querySelector("dialog[open]")) {
            ui.error("Save or discard the open changes before printing."); return;
        }
        const button = $("#todo-print"); button.disabled = true;
        try {
            if (ui.busy || ui.blocked || PlannerInlineTiming.dirty || PlannerInlineTiming.blocked) {
                ui.error("Finish the current change before printing."); return;
            }
            const query = new URLSearchParams({ template:String(view.isTemplate), returnUrl:location.pathname + location.search });
            const date = params.get("date") || view.occurrenceDate;
            if (date) query.set("date", date);
            location.href = "/Print/Todo/" + view.entry.id + "?" + query;
        } finally { button.disabled = false; }
    };
    const rename=()=>PlannerActions.inlineTitle($("[data-todo-title]"),"E",view.entry.id,view.entry.version,reload);
    $("#todo-rename").onclick=rename;
    $("#todo-schedule-link").onclick=()=>PlannerSchedule.open("E",view.entry.id,{occurrence:params.get("date"),after:async result=>{
        await reload(result?.date ?? null);
        if(result?.date) params.set("date",result.date); else params.delete("date");
        history.replaceState(null,"",location.pathname+(params.size?"?"+params:""));
    }}).catch(e=>ui.error(e.message));
    $("#todo-retire").onclick=async()=>{PlannerActions.retire("E",view.entry.id,view.entry.version,view.context.calendarVersion,view.entry.title,()=>{location.href=root.querySelector(".back-link")?.href||"/Todos/Search";},ui.names[view.entry.type].toLowerCase());};
    const holder = $("#todo-details"), params = new URLSearchParams(location.search);
    // Rebuild the details view from the server so occurrence progress, completion locks and template
    // state stay authoritative.
    async function reload(date=params.get("date")) {
        view = await ui.request("/Entries/Data/"+view.entry.id+"?"+new URLSearchParams(date?{date,template:view.isTemplate}:{template:view.isTemplate}));
        render();
    }
    function action(command) {
        return ui.write(`/Entries/Action/${view.entry.id}`, { expectedVersion: view.entry.version, calendarVersion: view.context.calendarVersion, date: view.occurrenceDate, ...command }, async () => { ui.close(); await reload(); $("#todo-status").textContent = "Changes saved."; });
    }
    // Completing the last unfinished item can lock this occurrence; require the same confirmation as
    // the whole-list completion action.
    function finish() {
        const scheduledRepeat = ["R","T"].includes(view.entry.type) && view.entry.isScheduled;
        ui.confirm("Is everything finished?", scheduledRepeat
            ? `Confirm this ${view.entry.type === "T" ? "to-do" : "list"} for ${ui.date(view.occurrenceDate)} is finished? This occurrence and earlier occurrences will become inactive and locked. Future occurrences will start incomplete.`
            : `Confirm “${view.entry.title}” is finished? This to-do will become inactive and locked.`, () => action({ action: "Complete" }));
    }
    function render() {
        if(PlannerInlineTiming.dirty || holder.querySelector("[data-todo-title] input"))return;
        PlannerInlineTiming.unmount();
        const e = view.entry;
        $("#todo-schedule-link").hidden=false;
        $("#todo-schedule-link").textContent=e.type==="P"?"Schedule reminders":"Add to schedule";
        $("#todo-retire").textContent="Delete or retire "+ui.names[e.type].toLowerCase();
        $("#todo-rename").disabled = view.isLocked && !view.isTemplate;
        $("#todo-rename").textContent = view.isLocked && !view.isTemplate ? "Rename unavailable (read only)" : "Rename";
        document.title = `${e.title} - Planner`;
        $("#todo-mode").textContent = view.isTemplate ? "Future lists template" : view.isLocked ? "Inactive · locked" : "View mode";
        $("#todo-edit").hidden = view.isLocked && !view.isTemplate && e.type !== "R";
        $("#todo-edit").setAttribute("aria-label", "Edit to-do"); $("#todo-edit").setAttribute("aria-pressed", "false");
        const target = view.nextDate || (!e.isRecurring && e.isScheduled ? e.date : null);
        const scheduleLink = e.type === "P" ? "" : target ? `<a class="btn btn-outline-primary" href="/Schedule/Day?date=${target}">${e.isRecurring ? "Next scheduled day" : "Open scheduled day"} · ${ui.date(target)}</a>` : '<span class="text-muted">No upcoming scheduled day</span>';
        const menu=$("#todo-options");menu.remove();
        holder.innerHTML = `<header class="routine-heading"><div><p class="eyebrow">${esc(ui.names[e.type])}</p><h1 data-todo-title tabindex="-1">${esc(e.title)}</h1>${e.type === "P" ? "" : `<p class="text-muted routine-date">${esc(ui.describe(e))}</p>`}${scheduleLink ? `<div class="todo-schedule-link">${scheduleLink}</div>` : ""}</div></header>
            ${view.isTemplate ? '<div class="alert alert-info">You are editing the template for future lists. Completed occurrences stay locked.</div>' : ["R","T"].includes(e.type) && e.isScheduled ? `<p class="text-muted">Occurrence: ${ui.date(view.occurrenceDate)}. ${e.type === "T" ? "Each date has its own completion." : "Each date has its own checklist."}</p>` : ""}
            ${view.isArchived ? '<p class="alert alert-secondary">A newer occurrence has been reached. This older list is inactive; its previous checkmarks are no longer retained.</p>' : ""}
            <div id="todo-progress"></div>`;
        const heading=$("[data-todo-title]");
        if(!view.isLocked||view.isTemplate){
            heading.tabIndex=0;heading.title="Rename";heading.onclick=event=>{if(event.target===heading)rename();};
            heading.onkeydown=event=>{if(event.target===heading && ["Enter","F2"].includes(event.key)){event.preventDefault();rename();}};
        }
        heading.parentElement.parentElement.append(menu);
        if (["S","T"].includes(e.type)) {
            $("#todo-progress").innerHTML = `<div class="todo-single ${view.isActive ? "" : "entry-inactive"}"><p>${esc(e.title)}</p><button class="btn ${view.isActive ? "btn-primary" : "btn-outline-secondary"}" id="todo-complete" ${view.isLocked ? "disabled" : ""}>${view.isActive ? "Complete to-do" : e.completedAtUtc || e.completedThroughDate && view.occurrenceDate <= e.completedThroughDate ? "Completed" : "Inactive"}</button></div>`;
        } else {
            const row = item => `<label class="todo-check-row ${item.isChecked ? "is-complete" : ""}"><input class="form-check-input entry-check" type="checkbox" data-check="${item.id}" ${item.isChecked ? "checked" : ""} ${view.isLocked || view.isTemplate ? "disabled" : ""}><span>${esc(item.text)}</span></label>`;
            const pending = view.items.filter(i => !i.isChecked), completed = view.items.filter(i => i.isChecked).sort((a,b) => (a.completedAtUtc || "").localeCompare(b.completedAtUtc || "") || a.position - b.position);
            const showEmptyEdit = !view.isLocked || view.isTemplate;
            const emptyList = `<div class="empty-state"><h2 class="h4">This list has no items yet.</h2>${showEmptyEdit ? '<button type="button" class="btn btn-primary" id="todo-edit-empty">Edit list</button>' : ""}</div>`;
            $("#todo-progress").innerHTML = `<div class="todo-check-list ${view.isLocked ? "entry-inactive" : ""}">${pending.map(row).join("") || (view.items.length ? '<p class="text-muted">Everything has been ticked off.</p>' : emptyList)}</div>${completed.length ? `<section class="todo-completed"><h2 class="h6">Completed · ${completed.length}</h2>${completed.map(row).join("")}</section>` : ""}${e.type !== "P" && !view.isLocked && !view.isTemplate && view.items.length ? '<button class="btn btn-primary mt-4" id="todo-complete">Complete this list</button>' : ""}`;
            const editEmpty = $("#todo-edit-empty");
            if (editEmpty) editEmpty.onclick = () => $("#todo-edit").click();
            holder.querySelectorAll("[data-check]").forEach(input => input.onchange = () => {
                const selected = input.checked, item = view.items.find(i => i.id === input.dataset.check); input.checked = item.isChecked;
                if (selected && e.type !== "P" && view.items.filter(i => !i.isChecked).length === 1) finish();
                else action({ action: "Check", itemId: item.id, selected });
            });
        }
        if ($("#todo-complete")) $("#todo-complete").onclick = finish;
    }
    $("#todo-edit").onclick = () => {if(ui.busy||ui.blocked)return;location.href="/Drafts/Edit?"+new URLSearchParams({kind:"E",sourceId:view.entry.id,returnUrl:location.pathname+location.search,...(params.has("date")?{date:params.get("date")}:{})});};
    window.addEventListener("beforeunload", event => { if (ui.busy || holder.querySelector("[data-todo-title] input")) { event.preventDefault(); event.returnValue = ""; } });
    render();
    setInterval(() => { if (!document.hidden && !ui.busy && !ui.blocked && !holder.querySelector("[data-todo-title] input") && !document.querySelector("dialog[open]")) reload().catch(error => ui.error(error.message)); }, 60000);
})();


document.addEventListener("planner:inline-timing-saved",event=>{
 if(event.detail.kind==="E")document.dispatchEvent(new CustomEvent("planner:timing-closed",{detail:event.detail}));
});
