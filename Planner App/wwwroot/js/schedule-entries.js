// Planner App/wwwroot/js/schedule-entries.js
// Adds to-do/task/appointment management to the calendar surface, alongside schedule.js routine
// scheduling. Reuses PlannerEntries forms and MVC Entries requests; planner-entries.css
// distinguishes kinds and activity state.

(() => {
    "use strict";
    const root = document.querySelector("[data-schedule-app]"); if (!root || root.dataset.settings === "true") return;
    const ui = PlannerEntries, esc = ui.escape;
    let current, calendar, sequence = 0, managerSequence = 0, managerContext, returnToManager;
    let openEntry = Number(new URLSearchParams(location.search).get("entry")) || null;
    const groupName = group => group === "todos" ? "To-dos" : group === "T" ? "To-dos" : "Appointments & events";
    const groupOf = type => ["S", "T", "O", "R", "P"].includes(type) ? "todos" : type;
    // Fetch entry occurrences separately from routine calendar state, using the visible day/range as
    // the projection boundary.
    async function loadCalendar() {
        if (!current) return;
        const mine = ++sequence, dates = current.state.days;
        try {
            const result = await ui.request(`/Entries/Calendar?start=${dates[0].date}&end=${dates.at(-1).date}`);
            if (mine !== sequence) return;
            if (result.context.calendarVersion !== current.state.settings.version) {
                if (!current.selecting) await window.PlannerSchedule.reload();
                return;
            }
            calendar = result; render();
            if (openEntry && current.activeDate) { const id = openEntry; openEntry = null; if (calendar.items.some(e => e.id === id && e.date === current.activeDate)) await edit(id); }
        } catch (error) { if (mine === sequence) {
            ui.error(error.message);
            const loading = root.querySelector("#day-entry-loading");
            if (loading) { loading.hidden = false; loading.textContent = "Other plans could not be loaded. Reload to try again."; }
        } }
    }
    document.addEventListener("planner:schedule-rendered", event => {
        current = event.detail;
        root.querySelectorAll("[data-manage-entries]").forEach(b => b.disabled = current.selecting);
        loadCalendar();
    });
    // Render entry chips or day cards using server activity state, preserving origin dates for
    // multi-day list navigation.
    function appointmentStatus(entry) {
        const date=entry.originDate||entry.date,today=calendar.context.today;
        if(entry.isAttended)return "Attended";
        if(date>today)return "Upcoming";
        return (Date.parse(today)-Date.parse(date))/86400000>5 ? "Attendance closed" : "Attendance not recorded";
    }
    function render() {
        if (!calendar || current.selecting) return;
        root.querySelectorAll("a.calendar-day").forEach(cell => {
            const date = new URL(cell.href).searchParams.get("date"), entries = calendar.items.filter(e => e.date === date);
            const day = current.state.days.find(d => d.date === date);
            const holder = cell.querySelector(".calendar-routines");
            const preview = PlannerCalendarNavigation.preview(day, entries);
            holder.innerHTML = preview.html;
            const count = preview.total;
            cell.querySelector(".compact-count").textContent = count ? count + (count === 1 ? " plan" : " plans") : "";
            cell.setAttribute("aria-label", PlannerCalendarNavigation.dayLabel(day, count));
        });
        root.querySelector("#day-planner-entries")?.remove();
        if (!current.activeDate) return;
        const day = current.activeDate, holder = document.createElement("div"); holder.id = "day-planner-entries";
        holder.innerHTML = ["todos", "A"].map(group => {
            const entries = calendar.items.filter(e => e.date === day && groupOf(e.type) === group);
            if (!entries.length) return "";
            return `<section class="day-entry-section"><h2 class="h4 mb-3">${esc(groupName(group))}</h2><div class="day-entry-grid">${entries.map(e => {
                const title = group === "todos" ? `<a class="entry-card-target" href="/Todos/Details/${e.id}?date=${e.originDate || day}&returnUrl=${encodeURIComponent(PlannerCalendarNavigation.dayUrl("edit", day, current.calendarMonth))}"><h3 class="entry-title">${esc(e.title)}</h3></a>` : `<button class="entry-open entry-card-target" data-open-entry="${e.id}"><h3 class="entry-title">${esc(e.title)}</h3></button>`;
                return `<article class="day-entry-card type-${e.type} ${e.type==="A"||e.isActive ? "" : "entry-inactive"}"><span class="routine-type">${esc(ui.names[e.type])}</span>${title}${e.isAllDay ? "<p>All day</p>" : e.time ? `<p>${ui.time(e.time)}${e.endTime ? ` – ${ui.time(e.endTime)}${e.endTime < e.time ? " (next day)" : ""}` : ""}</p>` : ""}${e.location ? `<p>Location: ${esc(e.location)}</p>` : ""}${e.attendees ? `<p>With: ${esc(e.attendees)}</p>` : ""}<span class="entry-status">${e.type==="A" ? appointmentStatus(e) : e.isActive ? "Active" : e.isCompleted ? "Completed" : "Inactive"}</span></article>`;
            }).join("")}</div></section>`;
        }).join("");
        root.querySelector("#day-view").append(holder);
        // Empty sections no longer host management buttons. The shared gateway always remains,
        // and the all-empty message appears only after the entry projection has loaded.
        root.querySelector("#day-entry-loading").hidden = true;
        root.querySelector("#day-empty-state").hidden = current.state.days.some(d => d.date === day && d.routines.length) ||
            calendar.items.some(e => e.date === day);
        holder.querySelectorAll("[data-open-entry]").forEach(b => b.onclick = () => edit(Number(b.dataset.openEntry)));
    }
    // Submit entry and calendar versions together, then refresh entry projections after the
    // acknowledged action.
    async function action(entry, command, after) {
        await ui.write(`/Entries/Action/${entry.id}`, { expectedVersion: entry.version, calendarVersion: calendar.context.calendarVersion, ...command }, async () => {
            await loadCalendar(); if (after) await after(); else ui.close();
            window.PlannerToast?.("Changes saved.");
        });
    }
    // The manager can browse scheduled definitions or switch to a picker of existing schedulable to-
    // dos without creating a duplicate definition.
    async function manage(group, page = 1, query = "", picker = false, existing = null) {
        managerContext = { group,page,query,picker };
        const mine = ++managerSequence;
        // A quick selection can arrive before the initial calendar read. Wait for its context
        // and exclusions, and abandon this choice if the user selects a different manager.
        if (!calendar) { await loadCalendar(); if (!calendar || mine !== managerSequence) return; }
        const day = current.activeDate;
        const locked = day && day < calendar.context.today;
        const noun = group === "todos" ? "to-do" : "appointment or event";
        const title = picker ? "Choose " + (group === "todos" ? "a to-do" : "an appointment or event")
            : "Manage " + groupName(group).toLowerCase();
        const addLabel = picker ? "Back to scheduled items" : "+ Add existing " + noun;
        const actions = group === "todos"
            ? `<button type="button" class="btn btn-primary" id="entry-add-existing">${addLabel}</button>
               <a class="btn btn-outline-primary" href="/Todos/Create">Create a to-do</a>`
            : `<button type="button" class="btn btn-primary" id="entry-existing-appointment">${addLabel}</button>
               <button type="button" class="btn btn-outline-primary" id="entry-add-new">Create an appointment or event</button>`;
        const dialog = existing || ui.showDialog(title, `
            <p class="manager-scope">${day ? ui.date(day) : "All dates"}${locked ? " · Read only" : ""}</p>
            <div class="entry-manager-actions" ${locked ? "hidden" : ""}>${actions}</div>
            <div data-entry-manager-search><label class="form-label" for="entry-manager-query">Search by name</label>
                <div class="d-flex gap-2"><input class="form-control" id="entry-manager-query" maxlength="150" value="${esc(query)}">
                <button class="btn btn-outline-secondary" type="submit">Search</button></div></div>
            <div class="entry-manager-list" aria-live="polite">Loading…</div>
            <nav class="entry-manager-pages" aria-label="Result pages" hidden></nav>`,
            '<button class="btn btn-outline-secondary" type="button" data-entry-close>Done</button>',
            () => manage(group, 1, dialog.querySelector("#entry-manager-query").value, picker,dialog), { manager:true });
        const field=dialog.querySelector("#entry-manager-query");
        if(!existing) PlannerUi.liveSearch(field,()=>manage(group,1,field.value,picker,dialog),()=>managerSequence++);
        if (group === "todos") dialog.querySelector("#entry-add-existing").onclick = () => manage("todos", 1, "", !picker);
        else dialog.querySelector("#entry-add-new").onclick = () => edit(null, group);
        if(group==="A")dialog.querySelector("#entry-existing-appointment").onclick=()=>manage("A",1,"",!picker);
        try {
            const result = await ui.request(`/Entries/Search?scope=${group === "todos" ? picker ? "schedulable" : "scheduledTodos" : picker ? "all" : "scheduled"}&type=${group === "todos" ? "" : group}&active=false&page=${page}&name=${encodeURIComponent(query)}${current.activeDate && !picker ? `&start=${current.activeDate}&end=${current.activeDate}` : ""}`);
            if (mine !== managerSequence || !dialog.open || !field.isConnected) return;
            calendar.context = result.context;
            dialog.querySelector("[data-entry-manager-search]").hidden = !query && result.totalCount <= 5 && document.activeElement!==field;
            const list = dialog.querySelector(".entry-manager-list");
            list.innerHTML = result.items.map(e => {
                const hide = day && (e.isRecurring || e.type === "P");
                const remove = hide ? "Hide on this day" : "Remove from schedule";
                const summary = e.isScheduled ? [e.date && ui.date(e.date),e.isAllDay ? "All day" : ui.time(e.time),e.isRecurring && "Repeats"].filter(Boolean).join(" · ") || "Scheduled" : "Not scheduled";
                const details = group === "todos" ? "Edit to-do" : "Edit appointment";
                return `<div class="entry-manager-row type-${esc(e.type)}">
                    <div><strong>${esc(e.title)}</strong><small>${esc(ui.names[e.type])} · ${esc(summary)}</small></div>
                    <div class="manage-item-actions">${locked ? "" : picker
                        ? `<button class="btn btn-outline-primary" type="button" data-edit="${e.id}">Choose</button>`
                        : `<button type="button" class="btn btn-sm btn-outline-secondary" data-edit="${e.id}">${details}</button>
                           <button type="button" class="btn btn-sm btn-outline-primary" data-schedule-entry="${e.id}">Edit schedule</button>
                           ${e.isScheduled ? `<button class="entry-manager-remove" type="button" data-remove="${e.id}" title="${remove}" aria-label="${remove} — ${esc(e.title)}">×</button>` : ""}`}
                    </div></div>`;
            }).join("") || `<p class="text-muted my-2">${query.trim() ? 'No matches. <button type="button" class="btn btn-link" data-clear>Clear search</button>' :
                picker ? "No existing items available." : "No " + groupName(group).toLowerCase() + " scheduled" + (day ? " for this day." : ".")}</p>`;
            if (list.querySelector("[data-clear]")) list.querySelector("[data-clear]").onclick = () => manage(group,1,"",picker);
            const refresh = async () => { await loadCalendar(); await manage(group,page,query,picker); };
            dialog.querySelectorAll("[data-schedule-entry]").forEach(button => button.onclick = async () => {
                const id = Number(button.dataset.scheduleEntry);
                const origin = day && (result.items.find(e => e.id === id)?.date || day);
                try {
                    if (group === "A") return await edit(id, group, false, true, origin);
                    await PlannerSchedule.open("E",id,{date:day,occurrence:origin,after:refresh});
                } catch (error) { ui.error(error.message); }
            });
            if (current.activeDate && !picker) {
                const hidden = (calendar.hiddenItems || []).filter(e => e.date === current.activeDate && groupOf(e.type) === group &&
                    (!query.trim() || e.title.toLowerCase().includes(query.trim().toLowerCase())));
                if (hidden.length) {
                    dialog.querySelector(".entry-manager-list").insertAdjacentHTML("beforeend",
                        `<details class="entry-hidden-items"><summary>Hidden on this day (${hidden.length})</summary><p class="small text-muted">Restore the repeating rule for an item without changing its other dates.</p>${hidden.map(e => `<div class="entry-manager-row"><div><strong>${esc(e.title)}</strong>${e.canRestore ? "" : '<small class="text-muted">This date is read only.</small>'}</div><button type="button" class="btn btn-sm btn-outline-primary" data-restore-hidden="${e.id}" ${e.canRestore ? "" : "disabled"}>Restore on this day</button></div>`).join("")}</details>`);
                    dialog.querySelectorAll("[data-restore-hidden]").forEach(button => button.onclick = () => {
                        const entry = hidden.find(e => e.id === Number(button.dataset.restoreHidden));
                        ui.confirm("Restore repeating rule?", `Remove the hidden-date choice for "${entry.title}" on ${ui.date(entry.date)}? Its repeating rule will decide whether it appears.`,
                            () => action(entry, { action:"Date", date:entry.date, selected:null }, () => manage(group,page,query,picker)), "Restore on this day");
                    });
                }
            }
            dialog.querySelectorAll("[data-edit]").forEach(b => b.onclick = async () => {
                const id=Number(b.dataset.edit), entry=result.items.find(e=>e.id===id);
                if(picker && entry?.type==="P"){
                    try {
                        await PlannerSchedule.open("E",id,{date:day,after:async()=>{
                            await Promise.all([loadCalendar(),manage("todos")]);
                        }});
                    } catch(error){ui.error(error.message);}
                    return;
                }
                return edit(id,group,picker);
            });
            dialog.querySelectorAll("[data-remove]").forEach(b => b.onclick = () => {
                const entry = result.items.find(e => e.id === Number(b.dataset.remove));
                const hide = day && (entry.isRecurring || entry.type === "P");
                const label = hide ? "Hide on this day" : "Remove from schedule";
                const command = hide ? {action:"HideOccurrence",date:entry.date || day}
                    : {action:"RemoveSchedule"};
                const explanation = hide ? `Hide “${entry.title}” on ${ui.date(day)}? Other dates stay scheduled.`
                    : `Remove “${entry.title}” from the calendar? You can schedule it again later.`;
                ui.confirm(label + "?", explanation, () => action(entry,command,() => manage(group,page,query,picker)),label,true);
            });
            ui.pages(dialog.querySelector(".entry-manager-pages"), result.pageNumber, result.totalPages, p => manage(group, p, query, picker));
        } catch (error) { if (mine === managerSequence) ui.error(error.message); }
    }
    async function edit(id, group, adding = false, scheduling = false, origin = null) {
        ++managerSequence;
        const parent = ui.captureDialog(), context = { ...managerContext };
        returnToManager = async (saved = false) => {
            if (!saved && parent) { parent.restore(); return; }
            await manage(context.group || group,context.page || 1,context.query || "",context.picker || false);
        };
        try {
            let view = id ? await ui.request(`/Entries/Data/${id}`) : null;
            if(id&&view.entry.type==="A"&&(scheduling||adding)){
                return await PlannerSchedule.open("E",id,{occurrence:origin,date:adding?current.activeDate:null,
                    after:async()=>{await loadCalendar();await returnToManager(true);}});
            }
            if(adding && view?.entry.type==="P")return PlannerActions.listDate(view,current.activeDate,()=>manage("todos"));
            if (id && !adding && view?.entry.type !== "A") {
                location.href="/Drafts/Edit?"+new URLSearchParams({kind:"E",sourceId:id,returnUrl:location.pathname+location.search});return;
            }
            group ||= groupOf(view?.entry.type);
            return await editView(view, id, group, adding, scheduling || adding);
        } catch (error) {
            if (id && group === "todos" && error.status === 400) {
                try {
                    const fallback = await ui.request(`/Entries/Data/${id}`);
                    group ||= groupOf(fallback.entry.type);
                    return await editView(fallback,id,group,adding);
                } catch (failure) { ui.error(failure.message); }
            } else ui.error(error.message);
        }
    }
    // Edit the definition through the shared form while keeping schedule removal, date exceptions
    // and permanent deletion as distinct commands.
    async function editView(view, id, group, adding, scheduling = false, from = null) {
        const context = view?.context || await ui.request("/Entries/Context"), entry = view?.entry || ui.blank(group, context);
        group ||= groupOf(entry.type);
        if (!id && current.activeDate && current.activeDate >= context.today && entry.type === "A") entry.date = current.activeDate;
        if (id && entry.type!=="A") return PlannerSchedule.open("E",id,{date:current.activeDate,occurrence:!adding && current.activeDate && view.occurrenceDate===current.activeDate?current.activeDate:null,after:async()=>{await loadCalendar();await returnToManager(true);}});
        let reminderChoice,assignment;
        const stage={};
        const creationToken=crypto.randomUUID();
        const dialog=ui.showDialog(id?"Edit appointment":"Add appointment / event",
            '<fieldset id="managed-entry-form"></fieldset><div data-appointment-reminders></div>',ui.cancel+ui.save,()=>{
            const definition=form.read(false,true,true);
            if(!definition.title){ui.error("Enter a title.");return;}
            for(const key of ["date","time","endTime","sameTimeEveryDay","times","isScheduled","isRecurring",
                "isAllDay","dayKind","weekdayMask","weekdayMode","intervalStartDate","intervalEvery","intervalUnit"])
                definition[key]=entry[key];
            if(!id){
                if(!editor.validate())return;
                definition.assignment=editor.read();
                definition.isScheduled=false;
            }
            ui.write(id?"/Entries/Save/"+id:"/Entries/Save",{creationToken,expectedVersion:entry.version,calendarVersion:context.calendarVersion,definition},async result=>{
                await loadCalendar();
                const finish=()=>returnToManager(true);
                if(stage.value&&result.id){
                    try{await window.PlannerReminders.commit({...stage.value,id:result.id});}
                    catch(error){window.alert("Appointment saved. Check reminders. "+error.message);}
                    await finish();
                }else if(reminderChoice?.checked&&result.id)window.PlannerReminders.afterSave("E",result.id,definition.assignment.repeat,finish);
                else await finish();
                window.PlannerToast?.("Changes saved.");
            });
        });
        if (id && !scheduling && ["A", "T"].includes(entry.type)) {
            const remove = document.createElement("button"); remove.type = "button"; remove.className = "btn btn-sm btn-danger entry-delete-definition";
            remove.textContent = entry.type === "A" ? "Delete appointment / event" : "Delete to-do";
            remove.onclick=()=>PlannerActions.retire("E",entry.id,entry.version,context.calendarVersion,entry.title,()=>manage(group),ui.names[entry.type].toLowerCase());
            dialog.querySelector("#managed-entry-form").before(remove);
        }
        const series=dialog.querySelector("#managed-entry-form");
        const form = ui.mountForm(series, entry, context, { draftOrder:true, schedulingOnly:scheduling });
        series.querySelector(".entry-definition").classList.add("appointment-details");
        dialog.querySelector("form").noValidate=true;
        let editor;
        if(!id){
            assignment=PlannerSchedule.fromEntry(entry);
            editor=PlannerSchedule.mount(dialog.querySelector("[data-appointment-reminders]"),assignment,context,{type:"A",stage});
            reminderChoice=window.PlannerReminders?.pending(editor.reminders,false,stage);
        }else if(entry.isScheduled){
            const duplicate=document.createElement("button");
            duplicate.type="button";duplicate.className="btn btn-outline-primary mt-3";
            duplicate.textContent="Duplicate appointment";
            duplicate.onclick=()=>{
                if(dialog._plannerDirty?.()){ui.error("Save your edits before duplicating.");return;}
                PlannerActions.transfer(view,current.activeDate,async()=>{await loadCalendar();await returnToManager(true);});
            };
            series.after(duplicate);
        }
        ui.guardDraft(dialog,()=>[form.read(false,true,true),editor?.read(),reminderChoice?.checked,stage.value],()=>returnToManager());
        ui.focusDialog(dialog.querySelector('[data-field="title"]'));
    }
    document.addEventListener("planner:timing-closed", event => { if (event.detail.kind === "E") { edit(event.detail.id); } });
    root.querySelectorAll("[data-manage-entries]").forEach(b => b.onclick = () => {
        root.querySelector("#manage-plans-toggle").focus(); manage(b.dataset.manageEntries);
    });
    // Expiry is calculated by the server, so appointments also change colour while a day remains open.
    setInterval(() => { if (!document.hidden && !ui.busy && !ui.blocked && !current?.selecting) loadCalendar(); }, 60000);
})();

