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
    function render() {
        if (!calendar || current.selecting) return;
        root.querySelectorAll(".calendar-entry-chip, .entry-more").forEach(e => e.remove());
        root.querySelectorAll("a.calendar-day").forEach(cell => {
            const date = new URL(cell.href).searchParams.get("date"), entries = calendar.items.filter(e => e.date === date);
            const day = current.state.days.find(d => d.date === date);
            const routineCount = day?.routines.length || 0;
            const holder = cell.querySelector(".calendar-routines");
            holder.insertAdjacentHTML("beforeend", entries.slice(0, 2).map(e => `<span class="calendar-entry-chip type-${e.type} ${e.isActive ? "" : "entry-inactive"}">${e.time ? `${ui.time(e.time)} ` : ""}${esc(e.title)}</span>`).join("") + (entries.length > 2 ? `<span class="more-routines entry-more">+${entries.length - 2} more plans</span>` : ""));
            const count = routineCount + entries.length;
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
                return `<article class="day-entry-card type-${e.type} ${e.isActive ? "" : "entry-inactive"}"><span class="routine-type">${esc(ui.names[e.type])}</span>${title}${e.isAllDay ? "<p>All day</p>" : e.time ? `<p>${ui.time(e.time)}${e.endTime ? ` – ${ui.time(e.endTime)}${e.endTime < e.time ? " (next day)" : ""}` : ""}</p>` : ""}${e.location ? `<p>Location: ${esc(e.location)}</p>` : ""}${e.attendees ? `<p>With: ${esc(e.attendees)}</p>` : ""}<span class="entry-status">${e.isActive ? "Active" : e.isCompleted ? "Completed" : "Inactive"}</span>${e.type === "A" ? `<span class="entry-status ms-2">${e.isAttended ? "Attended" : "Attendance not recorded"}</span>` : ""}</article>`;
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
    async function manage(group, page = 1, query = "", picker = false) {
        managerContext = { group,page,query,picker };
        const mine = ++managerSequence;
        // A quick selection can arrive before the initial calendar read. Wait for its context
        // and exclusions, and abandon this choice if the user selects a different manager.
        if (!calendar) { await loadCalendar(); if (!calendar || mine !== managerSequence) return; }
        const dialog = ui.showDialog(picker ? group === "A" ? "Choose an appointment" : "Choose a to-do" : `Manage ${groupName(group)}${current.activeDate && !picker ? " for this day" : ""}`, `<div class="d-flex gap-2 flex-wrap entry-manager-actions">${group === "todos" ? `<button type="button" class="btn btn-primary entry-manager-mode" id="entry-add-existing">${picker ? "Edit scheduled to-dos" : "+ Add existing to-do"}</button><a class="btn btn-outline-primary" href="/Todos/Create">Create a to-do</a>` : '<button type="button" class="btn btn-primary" id="entry-add-new">+ Add</button>' + (group==="A"?'<button type="button" class="btn btn-outline-primary" id="entry-existing-appointment">'+(picker?'Edit scheduled appointments':'Add existing appointment')+'</button>':"")}</div><div data-entry-manager-search><label class="form-label mt-3" for="entry-manager-query">Search by name</label><div class="d-flex gap-2"><input class="form-control" id="entry-manager-query" maxlength="150" value="${esc(query)}"><button class="btn btn-outline-secondary" type="submit">Search</button></div></div><p class="small text-muted mt-2 entry-manager-help">${picker ? "Select a list to choose its weekdays or add it to an individual date. Permanent lists schedule a compact link to their shared checklist." : current.activeDate ? "Manage this date. Repeating items are hidden only on this day; one-off appointments are deleted." : "Remove all calendar occurrences here. Repeating items can be permanently deleted from their edit screen."}</p><div class="entry-manager-list" aria-live="polite">Loading…</div><nav class="entry-manager-pages" aria-label="Result pages"></nav>`, '<button class="btn btn-outline-secondary" type="button" data-entry-close>Done</button>', () => manage(group, 1, dialog.querySelector("#entry-manager-query").value, picker), { manager:true });
        if (group === "todos") dialog.querySelector("#entry-add-existing").onclick = () => manage("todos", 1, "", !picker);
        else dialog.querySelector("#entry-add-new").onclick = () => edit(null, group);
        if(group==="A")dialog.querySelector("#entry-existing-appointment").onclick=()=>manage("A",1,"",!picker);
        try {
            const result = await ui.request(`/Entries/Search?scope=${group === "todos" ? picker ? "schedulable" : "scheduledTodos" : "all"}&type=${group === "todos" ? "" : group}&active=false&page=${page}&name=${encodeURIComponent(query)}${current.activeDate && !picker ? `&start=${current.activeDate}&end=${current.activeDate}` : ""}`);
            if (mine !== managerSequence || !dialog.open) return;
            calendar.context = result.context;
            // A short date-specific appointment list needs Add, not a dominant search form.
            // Keep an active query visible even when it has no matches, and retain search in pickers.
            dialog.querySelector("[data-entry-manager-search]").hidden =
                group === "A" && !!current.activeDate && !picker && !query.trim() && result.totalPages <= 1;
            dialog.querySelector(".entry-manager-list").innerHTML = result.items.map(e => `<div class="entry-manager-row ${e.isActive ? "" : "entry-inactive"}"><div><strong>${esc(e.title)}</strong><small>${esc(ui.names[e.type])} · ${e.isScheduled ? ui.date(e.date) : "Not scheduled"}</small></div><button class="btn btn-sm btn-outline-primary" type="button" data-edit="${e.id}">${picker ? "Choose" : "Edit"}</button>${!picker ? `<button class="btn btn-sm btn-outline-danger entry-manager-remove" type="button" data-remove="${e.id}" aria-label="Remove ${esc(e.title)}" ${!e.isScheduled ? "disabled" : ""}>×</button>` : ""}</div>`).join("") || '<p class="text-muted p-3">No entries found.</p>';
            if (current.activeDate && !picker) {
                const hidden = (calendar.hiddenItems || []).filter(e => e.date === current.activeDate && groupOf(e.type) === group &&
                    (!query.trim() || e.title.toLowerCase().includes(query.trim().toLowerCase())));
                if (hidden.length) {
                    dialog.querySelector(".entry-manager-list").insertAdjacentHTML("beforeend",
                        `<details class="entry-hidden-items"><summary>Hidden on this day (${hidden.length})</summary><p class="small text-muted">Restore the repeating rule for an item without changing its other dates.</p>${hidden.map(e => `<div class="entry-manager-row"><div><strong>${esc(e.title)}</strong>${e.canRestore ? "" : '<small class="text-muted">This date is read only.</small>'}</div><button type="button" class="btn btn-sm btn-outline-primary" data-restore-hidden="${e.id}" ${e.canRestore ? "" : "disabled"}>Restore rule</button></div>`).join("")}</details>`);
                    dialog.querySelectorAll("[data-restore-hidden]").forEach(button => button.onclick = () => {
                        const entry = hidden.find(e => e.id === Number(button.dataset.restoreHidden));
                        ui.confirm("Restore repeating rule?", `Remove the hidden-date choice for "${entry.title}" on ${ui.date(entry.date)}? Its repeating rule will decide whether it appears.`,
                            () => action(entry, { action:"Date", date:entry.date, selected:null }, () => manage(group,page,query,picker)), "Restore rule");
                    });
                }
            }
            dialog.querySelectorAll("[data-edit]").forEach(b => b.onclick = () => edit(Number(b.dataset.edit), group, picker));
            dialog.querySelectorAll("[data-remove]").forEach(b => b.onclick = () => {
                const entry = result.items.find(e => e.id === Number(b.dataset.remove));
                if(entry.type==="P")return ui.request("/Entries/Data/"+entry.id).then(view=>PlannerActions.listDate(view,current.activeDate,()=>manage("todos")));
                const deleting = entry.type === "A" && !entry.isRecurring;
                if(deleting)return PlannerActions.retire("E",entry.id,entry.version,calendar.context.calendarVersion,entry.title,()=>manage(group),ui.names[entry.type].toLowerCase());
                const day = current.activeDate;
                const command = deleting ? { action: "Delete" } : day ? { action: "HideOccurrence", date: calendar.items.find(e => e.id === entry.id && e.date === day)?.originDate || day } : { action: "RemoveSchedule" };
                const explanation = deleting ? `Permanently delete “${entry.title}”? This is a one-off appointment or event.` : day ? `Hide “${entry.title}” on ${ui.date(day)}? Other dates remain unchanged. ${group === "todos" ? "The to-do remains in your library." : "To delete the entire repeating entry, use Delete in its edit screen."}` : `Remove every calendar occurrence of “${entry.title}”? ${group === "todos" ? "The to-do stays in your library." : "Its details are kept; use Edit to schedule it again, or delete it permanently."}`;
                ui.confirm(deleting ? "Delete appointment or event?" : day ? "Hide on this day?" : "Remove from schedule?", explanation, () => action(entry, command, () => manage(group,page,query,picker)), deleting ? "Delete" : day ? "Hide on this day" : "Remove from schedule", true);
            });
            ui.pages(dialog.querySelector(".entry-manager-pages"), result.pageNumber, result.totalPages, p => manage(group, p, query, picker));
        } catch (error) { if (mine === managerSequence) ui.error(error.message); }
    }
    async function edit(id, group, adding = false) {
        ++managerSequence;
        const parent = ui.captureDialog(), context = { ...managerContext };
        returnToManager = async (saved = false) => {
            if (!saved && parent) { parent.restore(); return; }
            await manage(context.group || group,context.page || 1,context.query || "",context.picker || false);
        };
        try {
            let view = id ? await ui.request(`/Entries/Data/${id}`) : null;
            if(adding&&view?.entry.type==="A")return PlannerActions.transfer(view,current.activeDate,()=>manage("A"));
            if(view?.entry.type==="P")return PlannerActions.listDate(view,current.activeDate,()=>manage("todos"));
            if (id && !adding && view?.entry.type !== "A") {
                location.href="/Drafts/Edit?"+new URLSearchParams({kind:"E",sourceId:id,returnUrl:location.pathname+location.search});return;
            }
            group ||= groupOf(view?.entry.type);
            return await editView(view, id, group, adding);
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
    async function editView(view, id, group, adding) {
        const context = view?.context || calendar.context, entry = view?.entry || ui.blank(group, context);
        group ||= groupOf(entry.type);
        if (!id && current.activeDate && current.activeDate >= context.today && entry.type === "A") entry.date = current.activeDate;
        if (id && entry.type!=="A") return PlannerSchedule.open("E",id,{date:current.activeDate,occurrence:!adding && current.activeDate && view.occurrenceDate===current.activeDate?current.activeDate:null,after:async()=>{await loadCalendar();await returnToManager(true);}});
        if (adding) entry.isScheduled = true;
        const creationToken = crypto.randomUUID();
        const dialog = ui.showDialog(id ? `Edit ${ui.names[entry.type].toLowerCase()}` : `Add ${ui.names[entry.type].toLowerCase()}`, '<div id="managed-entry-form"></div>', `${id && entry.type === "R" ? '<button type="button" class="btn btn-outline-primary me-auto" id="entry-manual-date">Add to an individual day</button>' : ""}${ui.cancel}${ui.save}`, () => {
            const definition = form.read(); if (!definition) return;
            ui.write(`/Entries/Save${id ? `/${id}` : ""}`, { creationToken, expectedVersion: entry.version, calendarVersion: context.calendarVersion, definition }, async () => { await loadCalendar(); await returnToManager(true); window.PlannerToast?.("Changes saved."); });
        });
        if (id && ["A", "T"].includes(entry.type)) {
            const remove = document.createElement("button"); remove.type = "button"; remove.className = "btn btn-sm btn-danger entry-delete-definition";
            remove.textContent = entry.type === "A" ? "Delete appointment / event" : "Delete to-do";
            remove.onclick=()=>PlannerActions.retire("E",entry.id,entry.version,context.calendarVersion,entry.title,()=>manage(group),ui.names[entry.type].toLowerCase());
            dialog.querySelector("#managed-entry-form").before(remove);
        }
        const form = ui.mountForm(dialog.querySelector("#managed-entry-form"), entry, context, { draftOrder:true, schedulingOnly:adding && entry.type !== "A" });
        if(adding && entry.type !== "A") {
            const summary=document.createElement("p");summary.textContent=entry.title+" — Choose when it appears. Edit its contents from its to-do page.";
            dialog.querySelector("#managed-entry-form").before(summary);
        }
        const originalDefinition = JSON.stringify(form.read(false,true));
        const canLeaveDefinition = () => {
            if (JSON.stringify(form.read(false,true)) !== originalDefinition) {
                ui.error("Save your changes before changing individual dates."); return false;
            }
            return true;
        };
        ui.guardDraft(dialog,() => form.read(false,true),() => returnToManager());
        ui.focusDialog(dialog.querySelector('[data-field="title"]'));

        const exceptions = (entry.dates || []).filter(d => d.date >= context.today && (!entry.completedThroughDate || d.date > entry.completedThroughDate));
        if (entry.isRecurring && exceptions.length) {
            const changes = document.createElement("details");
            changes.innerHTML = `<summary>Individual date changes · ${exceptions.length}</summary><p class="small text-muted mt-2">Restore a date to let the repeating rule decide whether it appears.</p>${exceptions.map(d => `<div class="d-flex align-items-center justify-content-between gap-2 mb-2"><span>${ui.date(d.date)} · ${d.isIncluded ? "Added" : "Hidden"}</span><button class="btn btn-sm btn-outline-secondary" type="button" data-restore-date="${d.date}">Restore rule</button></div>`).join("")}`;
            dialog.querySelector("#managed-entry-form").append(changes);
            changes.querySelectorAll("[data-restore-date]").forEach(button => button.onclick = async () => {
                if (!canLeaveDefinition()) return;
                ui.confirm("Restore repeating rule?", `Remove the individual date choice for ${ui.date(button.dataset.restoreDate)}?`, () => action(entry, { action: "Date", date: button.dataset.restoreDate, selected: null }, () => manage(group)), "Restore rule");
            });
        }
        if (dialog.querySelector("#entry-manual-date")) dialog.querySelector("#entry-manual-date").onclick = async () => {
            if (!canLeaveDefinition()) return;
            const parent = ui.captureDialog();
            manualDate(entry, context, () => parent.restore());
        };
    }
    // A date exception can explicitly include/exclude an occurrence or restore its underlying
    // repeating rule.
    function manualDate(entry, context, back) {
        let earliest = context.today;
        if (entry.completedThroughDate && entry.completedThroughDate >= earliest) {
            const date = new Date(entry.completedThroughDate + "T12:00:00Z"); date.setUTCDate(date.getUTCDate() + 1); earliest = date.toISOString().slice(0, 10);
        }
        if (earliest > context.maxDate) { ui.error("All dates within the planning limit have already been completed."); return; }
        const chosen = current.activeDate && current.activeDate >= earliest ? current.activeDate : earliest;
        const dialog = ui.showDialog("Add list to a day", `<p>${esc(entry.title)}</p><label for="entry-picked-date" class="form-label">Date</label><input class="form-control" id="entry-picked-date" type="date" min="${earliest}" max="${context.maxDate}" value="${chosen}" required><p class="small text-muted mt-3">Adds this date without changing the repeating rule.</p>`, ui.cancel + ui.save, () => action(entry, { action: "Date", date: dialog.querySelector("#entry-picked-date").value, selected: true }, () => returnToManager(true)), { onCancel:back });
        ui.guardDraft(dialog,() => ({ date:dialog.querySelector("#entry-picked-date").value }),back);
    }
    document.addEventListener("planner:timing-closed", event => { if (event.detail.kind === "E") { edit(event.detail.id); } });
    root.querySelectorAll("[data-manage-entries]").forEach(b => b.onclick = () => {
        root.querySelector("#manage-plans-toggle").focus(); manage(b.dataset.manageEntries);
    });
    // Expiry is calculated by the server, so appointments also change colour while a day remains open.
    setInterval(() => { if (!document.hidden && !ui.busy && !ui.blocked && !current?.selecting) loadCalendar(); }, 60000);
})();

