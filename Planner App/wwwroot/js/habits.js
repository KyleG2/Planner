// Planner App/wwwroot/js/habits.js
// Habit tracker, template library and condition editor. MVC Habits endpoints return the
// authoritative book/record versions and correction window. Uses PlannerEntries autosave helpers,
// PlannerUi and habits.css/mobile.css.

(() => {
    "use strict";
    const root = document.querySelector("#habit-app"); if (!root) return;
    const $ = selector => root.querySelector(selector), esc = value => String(value ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
    const error = message => { $("#habit-error").textContent = message; $("#habit-error").hidden = !message; };
    const dateText = date => new Date(date + "T12:00:00").toLocaleDateString(undefined, { day: "numeric", month: "short", year: "numeric" });
    // Authenticated writes carry antiforgery. Treat login redirects as an expired session rather
    // than trying to render login HTML as tracker JSON.
    async function request(url, body) {
        const response = await fetch(url, body === undefined ? {} : { method: "POST", headers: { "Content-Type": "application/json", RequestVerificationToken: $("[name=__RequestVerificationToken]").value }, body: JSON.stringify(body) });
        if (response.status === 401 || response.redirected) throw Error("Your session ended. Sign in again, then reopen this tracker.");
        const data = await response.json(); if (!response.ok) { const failure = Error(data.detail || "The change could not be saved. Reload before trying again."); failure.status = response.status; throw failure; } return data;
    }
    function pages(holder, data, change) { PlannerUi.pages(holder, data.pageNumber, data.totalPages, change); }
    // The template-library page shares this module but exits before mounting the monthly/template
    // editor.
    if (root.dataset.mode === "search") {
        let sequence = 0;
        async function search(page = 1) {
            const mine = ++sequence; error("");
            try {
                const data = await request(`/Habits/Search?name=${encodeURIComponent($("#habit-query").value)}&page=${page}`); if (sequence !== mine) return;
                $("#habit-search-status").textContent = `${data.totalCount} template${data.totalCount === 1 ? "" : "s"}`;
                $("#habit-results").innerHTML = data.items.map(t => `<a class="routine-card routine-card-link habit-template-card" href="/Habits/Template/${t.id}"><span class="routine-type">Habit template</span><h2 title="${esc(t.title)}">${esc(t.title)}</h2><p>${t.habitCount} habit${t.habitCount === 1 ? "" : "s"}</p><small>Updated ${new Date(t.modifiedOnUtc.endsWith("Z") ? t.modifiedOnUtc : t.modifiedOnUtc + "Z").toLocaleDateString()}</small></a>`).join("") || '<p class="text-muted">No templates yet. Create one to build a reusable starting point.</p>';
                pages($("#habit-pages"), data, search);
            } catch (e) { if (mine === sequence) error(e.message); }
        }
        PlannerUi.liveSearch($("#habit-query"),()=>search(),()=>sequence++);
        $("#habit-search").onsubmit = event => { event.preventDefault(); search(); }; search(); return;
    }
    const template = root.dataset.mode === "template", dialog = $("#habit-dialog");
    const zone = Intl.DateTimeFormat().resolvedOptions().timeZone, now = new Date(), query = new URLSearchParams(location.search);
    let year = Number(query.get("year")) || now.getFullYear(), month = Number(query.get("month")) || now.getMonth() + 1;
    let habitAuto, definitionBlocked = false;
    const definitionKey = () => "planner.habit.definition." + (book().month || root.dataset.id);
    function renderRecovery() {
        let stored; try { stored = JSON.parse(sessionStorage.getItem(definitionKey())); } catch {}
        $("#habit-recovery").hidden = !stored;
        if (stored) $("#habit-recovery-titles").textContent = stored.definitions.map(h => h.title).join(", ") || "A saved month setup was selected.";
    }
    function requestDialogClose() {
        if (busy) return;
        if (!dialog._plannerDirty?.()) { dialog.close(); return; }
        const prompt = PlannerEntries.confirm("Discard unsaved changes?", "Keep editing to finish this habit, or discard the unsaved draft.",
            () => { PlannerEntries.close(); dialog.close(); }, "Discard changes", true,
            {local:true,onCancel:() => PlannerEntries.close()});
        prompt.querySelector("[data-entry-close]").textContent = "Keep editing";
    }
    let page, editing = template, busy = false, options, cellMenu, selectedCell, activeInput, generation = 0;
    // Phone users initially see Day view; the chosen view and selected date are independent of the
    // tracker's saved definition.
    let view = !template && matchMedia("(max-width:600px)").matches ? "day" : "month", selectedDay = /^\d{4}-\d{2}-\d{2}$/.test(query.get("date") || "") ? query.get("date") : null;
    if (selectedDay) { year = Number(selectedDay.slice(0, 4)); month = Number(selectedDay.slice(5, 7)); }
    try { if (!template && ["day", "month"].includes(sessionStorage.getItem("planner.habitView"))) view = sessionStorage.getItem("planner.habitView"); } catch { }
    const book = () => page.book;
    const clone = value => JSON.parse(JSON.stringify(value));
    const kindName = { success: "Success", time: "Time", number: "Number" };
    let statusTimer;
    function status(text) {
        const el=$("#habit-status"), saved=text==="All changes saved.";
        clearTimeout(statusTimer);
        el.classList.toggle("habit-saved",saved);
        el.textContent=saved ? "✓ Saved" : text;
        if(saved) statusTimer=setTimeout(()=>el.textContent="",1800);
    }
    function closeCell() { cellMenu?.remove(); cellMenu = null; selectedCell?.classList.remove("cell-selected"); selectedCell = null; }
    function modal(title, body, footer, submit) {
        closeCell(); if (dialog.open) dialog.close();
        dialog.innerHTML = `<form><h2 id="habit-dialog-title">${esc(title)}</h2><div class="habit-modal-error text-danger mb-2" role="alert"></div>${body}<footer>${footer}</footer></form>`;
        habitAuto?.dispose(); habitAuto = null; dialog._plannerDirty = null;
        dialog.oncancel = event => { event.preventDefault(); requestDialogClose(); };
        dialog.querySelectorAll("[data-cancel]").forEach(b => b.onclick = requestDialogClose);
        dialog.querySelector("form").onsubmit = async event => {
            event.preventDefault(); if (busy) return;
            try { await submit?.(); } catch (e) { dialog.querySelector(".habit-modal-error").textContent = e.message; }
        };
        dialog.showModal(); return dialog;
    }
    dialog.addEventListener("click", event => {
        const bounds = dialog.getBoundingClientRect();
        if (event.target === dialog && (event.clientX < bounds.left || event.clientX > bounds.right || event.clientY < bounds.top || event.clientY > bounds.bottom)) requestDialogClose();
    });
    dialog.addEventListener("cancel", event => { if (busy) event.preventDefault(); });
    const cancel = '<button type="button" class="btn btn-secondary" data-cancel>Cancel</button>', saveButton = '<button class="btn btn-primary" type="submit">Save</button>';
    // Serialize explicit writes and restore each control's previous disabled state, retaining the
    // open editor when a request fails.
    async function write(url, body) {
        if (definitionBlocked && url === "/Habits/Save") throw Error("Reload to review the saved tracker and recovery copy before editing again.");
        if (busy) throw Error("Wait for the current change to finish saving."); busy = true; status("Saving…"); error("");
        const controls = [...root.querySelectorAll("button,input,select")].map(button => ({ button, disabled: button.disabled }));
        controls.forEach(c => c.button.disabled = true);
        try { const result = await request(url, body); status("All changes saved."); return result; }
        catch (e) {
            if (url === "/Habits/Save" && (!e.status || e.status >= 500 || e.status === 409)) definitionBlocked = true;
            status("Not saved or unconfirmed. Your editor and recovery copy retain the changes."); throw e;
        }
        finally { busy = false; controls.forEach(c => c.button.disabled = c.disabled); }
    }
    // Adopt the returned book/version after a definition save. The first template save also replaces
    // the temporary creation URL.
    async function saveBook(definitions = book().definitions, title = book().title, importTemplateId = null, importMonthId = null, importSourceVersion = null, effectiveDate = null, cancelVersion = null) {
        const body = { id: book().id, month: book().month, title, timeZoneId: book().timeZoneId, expectedVersion: book().version, definitions, importTemplateId, importMonthId, importSourceVersion, effectiveDate, ...cancelVersion };
        sessionStorage.setItem(definitionKey(), JSON.stringify(body));
        const result = await write("/Habits/Save", body);
        sessionStorage.removeItem(definitionKey());
        if (!result) return; page = result;
        if (template) { root.dataset.id = book().id; history.replaceState(null, "", `/Habits/Template/${book().id}`); }
        render();
    }
    // Render either the monthly table or Day cards from the same authoritative records and server-
    // supplied edit boundaries.
    function render() {
        closeCell(); const b = book(), hasHabits = b.definitions.length > 0;
        if (!page.canEditLayout) editing = false;
        root.classList.toggle("is-editing", editing);
        if (!template) {
            $("#habit-edit").textContent = editing ? "Done" : "Edit";
            const short=date=>new Date(date+"T12:00:00Z").toLocaleDateString("en-GB",{timeZone:"UTC",day:"numeric",month:"short"});
            $("#habit-range").textContent="Editable "+(page.editableFrom.slice(0,7)===page.today.slice(0,7)?Number(page.editableFrom.slice(-2)):short(page.editableFrom))+"–"+short(page.today);
            $(".habit-layout-toolbar").hidden=!hasHabits;
            $("#habit-edit").setAttribute("aria-pressed", String(editing));
            $("#habit-edit").setAttribute("aria-label", editing ? "Finish editing habits" : "Edit tracked habits");
            $("#habit-edit").disabled = !page.canEditLayout;
            $("#habit-edit").classList.toggle("is-editing", editing);
        } else { $("#habit-template-title").value = b.title; $("#habit-template-menu").hidden = !b.version; }
        $("#habit-add").hidden = !page.canEditLayout || !hasHabits || (!template && !editing);
        $("#habit-add").disabled = !page.canEditLayout;
        $("#habit-add").textContent = "+ Add habit";
        $("#habit-import").disabled = !page.canEditLayout;
        $("#habit-fresh").disabled = !page.canEditLayout;
        renderRecovery();
        $("#habit-empty").hidden = hasHabits; $("#habit-legend").hidden = template || !hasHabits;
        const rangeDate = date => new Date(date + "T12:00:00Z").toLocaleDateString("en-GB",
            { timeZone: "UTC", day: "numeric", month: "short", year: "numeric" });
        $("#habit-edit-window").textContent = template
            ? "Template preview. These sample days show the layout."
            : `You can record today and the previous five days, ${rangeDate(page.editableFrom)} to ${rangeDate(page.today)} (${b.timeZoneId}). Earlier dates are frozen. Future dates become available on that day.`;
        $("#habit-blank-key").hidden = view === "day";
        if (!template) {
            $("#habit-view-controls").hidden = !hasHabits;
            renderNavigation();
            root.querySelectorAll("[data-habit-view]").forEach(button => button.setAttribute("aria-pressed", String(button.dataset.habitView === view)));
        }
        $("#habit-grid").classList.toggle("habit-day-grid", !template && view === "day");
        if (!hasHabits) { $("#habit-grid").innerHTML = ""; return; }
        const days = template ? 31 : new Date(year, month, 0).getDate();
        const monthPrefix = template ? "" : `${String(year).padStart(4, "0")}-${String(month).padStart(2, "0")}-`;
        const cellContent = (identity, date, day) => {
            const h=template ? identity : PlannerHabitTimeline.at(identity,date) || PlannerHabitTimeline.forRecord(identity,date,page.today,page.editableFrom);
            if(!h)return `<div class="habit-cell habit-not-tracked" role="img" aria-label="${dateText(date)}, ${esc(identity.title)}, not tracked" title="Not tracked on this date">&mdash;</div>`;
            const editable = !template && date >= page.editableFrom && date <= page.today;
            const value = b.records.find(r => r.habitId === h.id && r.date === date)?.value;
            const text = h.kind === "success" ? ({ Y: "✓", N: "×", "-": "−" }[value] || "") : value ?? "";
            const colour = h.kind === "success" ? value === "Y" ? "habit-success" : value === "N" ? "habit-failure" : "" : "";
            const label = `${h.title} (${kindName[h.kind]}${h.dependencies.length ? ", automatic: " + h.dependencies.map(d=>[d.comparison,d.threshold].filter(Boolean).join(" ") || d.kind).join(", ") : ""}), day ${day}: ${value == null ? "not recorded" : h.kind === "success" ? ({ Y: "success", N: "not completed", "-": "not applicable" }[value]) : value}`;
            return editable ? `<button type="button" class="habit-cell ${colour}" data-cell title="${esc(label)}" aria-label="${esc(label)}">${esc(text) || (view === "day" ? '<span class="text-muted small">Tap to record</span>' : "")}</button>` : `<div class="habit-cell habit-locked ${colour}" title="${esc(label)}. ${template ? "Template preview" : date > page.today ? "Future dates cannot be edited" : "This record is frozen"}" aria-label="${esc(label + '. ' + (template ? 'Template preview' : date > page.today ? 'Future date' : 'Frozen record'))}">${esc(text) || (!template && view === "day" ? '<span class="small">' + (date > page.today ? "Future date" : "Frozen · not recorded") + '</span>' : "")}</div>`;
        };
        if (!template && view === "day") {
            const first = monthPrefix + "01", last = monthPrefix + String(days).padStart(2, "0");
            if (!selectedDay || selectedDay < first || selectedDay > last) selectedDay = page.today >= first && page.today <= last ? page.today : first;
            $("#habit-day-date").value = selectedDay;
            const dateState = selectedDay > page.today ? "This date is in the future."
                : selectedDay < page.editableFrom ? "This date is frozen." : "";
            $("#habit-grid").innerHTML = `${dateState ? `<p class="habit-date-state">${dateState}</p>` : ""}<div class="habit-day-list">${b.definitions.map(identity => { const h=PlannerHabitTimeline.at(identity,selectedDay) || PlannerHabitTimeline.forRecord(identity,selectedDay,page.today,page.editableFrom) || identity; return `<article class="habit-day-card"><h2>${editing ? `<button type="button" class="habit-day-title" data-habit="${h.id}" aria-label="Manage ${esc(h.title)}">${esc(h.title)}</button>` : esc(h.title)}</h2><p>${kindName[h.kind]}${h.dependencies.length ? " · Automatic" : ""}</p><div data-cell-habit="${h.id}" data-date="${selectedDay}">${cellContent(identity, selectedDay, Number(selectedDay.slice(-2)))}</div></article>`; }).join("")}</div>`;
            bindCells(); return;
        }
        const widths = b.definitions.map(h => ({success:64, number:76, time:80}[h.kind]));
        const minimum = 40 + widths.reduce((sum,width) => sum + width,0);
        const columns = widths.map(() => "<col>").join("");
        const headings = b.definitions.map((h,index) => {
            const title = esc(h.title);
            const label = `<span>${title}</span><small>${kindName[h.kind]}${h.dependencies.length ? " · Automatic" : ""}</small>`;
            return `<th scope="col" class="habit-column" style="min-width:${widths[index]}px">${editing
                ? `<button type="button" class="habit-heading" data-habit="${h.id}" title="${title}" aria-label="Edit ${title}">${label}</button>`
                : `<div class="habit-heading" title="${title}">${label}</div>`}</th>`;
        }).join("");
        const caption = template ? b.title + " template preview" : new Date(monthPrefix + "01T12:00:00Z").toLocaleDateString("en-GB",{timeZone:"UTC",month:"long",year:"numeric"}) + " habit tracker";
        let html = `<table class="habit-grid" style="min-width:${minimum}px"><caption class="visually-hidden">${esc(caption)}</caption>
            <colgroup><col style="width:40px">${columns}</colgroup><thead><tr><th scope="col" class="habit-day-heading">Day</th>${headings}</tr></thead><tbody>`;
        for(let day=1; day<=days; day++){
            const date = monthPrefix + String(day).padStart(2,"0");
            const dayState = date > page.today ? "Future" : date < page.editableFrom ? "Frozen" : "";
            html += `<tr class="${date===page.today?"habit-today":""}"><th scope="row">${day}${!template && dayState
                ? `<small class="habit-day-state">${dayState}</small>` : ""}</th>${b.definitions.map(h =>
                    `<td data-cell-habit="${h.id}" data-date="${date}">${cellContent(h,date,day)}</td>`).join("")}</tr>`;
        }
        $("#habit-grid").innerHTML = html + "</tbody></table>";
        bindCells();
    }
    function bindCells() {
        root.querySelectorAll("[data-habit]").forEach(button => button.onclick = () => editHabit(button.dataset.habit));
        root.querySelectorAll("[data-cell]").forEach(button => button.onclick = () => activate(button.closest("[data-cell-habit]")));
        root.querySelectorAll("[data-cell]").forEach(button => button.onkeydown = event => {
            const directions={ArrowLeft:[0,-1],ArrowRight:[0,1],ArrowUp:[-1,0],ArrowDown:[1,0]};
            if (!(event.key in directions)) return;
            const [dr,dc]=directions[event.key];
            const cell=button.closest("td"),table=cell?.closest("table");
            let next;
            if (table) {
                let row=cell.parentElement.rowIndex+dr,col=cell.cellIndex+dc;
                while (row>0 && row<table.rows.length && col>0 && col<table.rows[row].cells.length) {
                    next=table.rows[row].cells[col].querySelector("[data-cell]");
                    if(next) break;
                    row+=dr;col+=dc;
                }
            } else {
                const cells=[...root.querySelectorAll("[data-cell]")];
                next=cells[cells.indexOf(button)+(dr||dc)];
            }
            if (next) { event.preventDefault(); next.focus(); }
        });
    }
    // Pass both book and record versions: a concurrent definition edit or automatic refresh can
    // invalidate this displayed cell.
    async function saveCell(cell, value) {
        if (busy) return;
        const habitId = cell.dataset.cellHabit, date = cell.dataset.date, old = book().records.find(r => r.habitId === habitId && r.date === date);
        try {
            const result = await write(`/Habits/Record/${book().id}`, { habitId, date, value, expectedVersion: old?.version ?? null, bookVersion: book().version });
            if (result) { if (date === page.today && value != null && value !== "") window.PlannerDemoTour?.complete("habit"); page = result; activeInput = null; render(); root.querySelector(`[data-cell-habit="${habitId}"][data-date="${date}"] button`)?.focus({preventScroll:true}); return true; }
        } catch (e) { error(e.message); }
        return false;
    }
    // Success habits use a tick/cross/dash menu; number/time habits temporarily replace only the
    // selected cell with an input.
    function activate(cell) {
        if (busy || activeInput) return; closeCell(); selectedCell = cell; cell.classList.add("cell-selected");
        const identity = book().definitions.find(h => h.id === cell.dataset.cellHabit), habit = PlannerHabitTimeline.forRecord(identity,cell.dataset.date,page.today,page.editableFrom);
        if(!habit)return;
        const record = book().records.find(r => r.habitId === habit.id && r.date === cell.dataset.date);
        if (habit.kind === "success") {
            cellMenu = document.createElement("div"); cellMenu.className = "habit-cell-menu"; cellMenu.setAttribute("role", "group"); cellMenu.setAttribute("aria-label", "Set habit result");
            cellMenu.innerHTML = '<button type="button" class="habit-choice habit-success" data-value="Y" aria-label="Success">✓</button><button type="button" class="habit-choice habit-failure" data-value="N" aria-label="Not completed">×</button><button type="button" class="habit-choice" data-value="-" aria-label="Not applicable">−</button><button type="button" class="habit-choice" data-value="" aria-label="Clear entry">⌫</button>';
            document.body.append(cellMenu); const bounds = cell.getBoundingClientRect(), width = cellMenu.offsetWidth;
            const compact = matchMedia("(max-width:600px)").matches;
            cellMenu.style.left = `${Math.max(5, Math.min(innerWidth - width - 5, compact ? bounds.left : bounds.right + width + 10 < innerWidth ? bounds.right + 6 : bounds.left - width - 6))}px`;
            cellMenu.style.top = `${Math.max(5, Math.min(innerHeight - cellMenu.offsetHeight - 5, compact ? bounds.bottom + 5 : bounds.top - 4))}px`;
            cellMenu.querySelectorAll("button").forEach(button => button.onclick = () => saveCell(cell, button.dataset.value || null));
            cellMenu.querySelector("button").focus(); return;
        }
        const input = document.createElement("input"); input.className = "habit-cell-input"; input.type = habit.kind === "time" ? "time" : "text";
        input.setAttribute("aria-label", `${habit.title}, ${dateText(cell.dataset.date)}`); input.value = record?.value ?? "";
        if (habit.kind === "number") { input.inputMode = "decimal"; input.maxLength = 7; }
        if (cell.matches("td") && habit.kind === "number") {
            // Leave the display button in the table's sizing calculation while the editor overlays it.
            const display = cell.querySelector("[data-cell]");
            display.style.visibility = "hidden";
            cell.append(input);
        } else cell.replaceChildren(input);
        activeInput = input; input.focus({preventScroll:true}); if (habit.kind === "number") input.select();
        let committed = false, cancelled = false;
        function clearEditor() {
            const position=$("#habit-grid").scrollLeft;
            render();
            $("#habit-grid").scrollLeft=position;
            root.querySelector(`[data-cell-habit="${cell.dataset.cellHabit}"][data-date="${cell.dataset.date}"] button`)?.focus({preventScroll:true});
        }
        const commit = async () => {
            if (committed || cancelled || busy) return;
            let value = input.value.trim();
            if (value && habit.kind === "number" && (!/^-?\d+(\.\d+)?$/.test(value) || value.replace(/\D/g, "").length > 4)) { error("Use at most four digits in total, with a decimal point if needed."); input.focus(); return; }
            if (!input.checkValidity()) { input.reportValidity(); return; }
            committed = true; activeInput = null;
            if (value === (record?.value ?? "")) { clearEditor(); return; }
            if (!await saveCell(cell, value || null)) { committed = false; activeInput = input; }
        };
        input.onkeydown = event => { if (event.key === "Enter") { event.preventDefault(); commit(); } if (event.key === "Escape") { event.preventDefault(); cancelled = true; activeInput = null; clearEditor(); } };
        input.onblur = commit;
    }
    document.addEventListener("pointerdown", event => { if (cellMenu && !cellMenu.contains(event.target) && !selectedCell?.contains(event.target)) closeCell(); });
    document.addEventListener("keydown", event => { if (event.key === "Escape" && cellMenu) { const button = selectedCell?.querySelector("button"); closeCell(); button?.focus(); } });
    window.addEventListener("scroll", () => { if (cellMenu) closeCell(); }, true); window.addEventListener("resize", closeCell);
    // Edit a cloned definition graph so cancelling cannot mutate the current tracker before a
    // successful save.
    async function editHabit(id, recovered = null) {
        if (busy || !page.canEditLayout) return;
        const originalBookId = book().id;
        try { options ??= await request("/Habits/Options"); } catch (e) { error(e.message); return; }
        if (book().id !== originalBookId) return;
        editing = true; render();
        const original = book().definitions.find(h => h.id === id), habit = clone(recovered || original || { id: crypto.randomUUID(), title: "", kind: "success", match: "all", dependencies: [] });
        let rules = clone(habit.dependencies);
        const firstChange=template ? "" : (book().month>page.today ? book().month : page.today);
        const lastChange=template ? "" : book().month.slice(0,8)+String(new Date(year,month,0).getDate()).padStart(2,"0");
        const planned=(habit.versions||[]).at(-1)?.from;
        const editFrom=habit.effectiveFrom>firstChange ? habit.effectiveFrom : firstChange;
        const chosenDate=habit.retiredFrom > editFrom ? habit.retiredFrom : planned && planned > editFrom ? planned : editFrom;
        const canDelete = !!original && (template || page.deletableHabitIds?.includes(id));
        const retired = !!original?.retiredFrom && original.retiredFrom <= page.today;
        const removalLabel = canDelete ? "Delete habit" : original && !retired ? "Retire habit" : "";
        const effectiveField = template || retired ? "" : `<label for="habit-effective-date" class="form-label">Change from this date</label>
            <input id="habit-effective-date" type="date" class="form-control mb-2" min="${editFrom}" max="${lastChange}" value="${chosenDate}" required>
            <p class="small text-muted">Earlier definitions and results are kept. Automatic results may update from this date.</p>`;
        const heading = !original ? "Add a habit" : template || retired ? "Manage habit" : "Change habit from a date";
        const form = modal(heading, `${effectiveField}
            <label for="habit-name" class="form-label">Habit title</label>
            <input id="habit-name" class="form-control mb-3" maxlength="100" value="${esc(habit.title)}" required autofocus>
            <label for="habit-kind" class="form-label">What would you like to track?</label>
            <button type="button" data-planner-help="habitKind" aria-label="Explain habit kinds">?</button>
            <select id="habit-kind" class="form-select mb-3"><option value="success">Success — tick, cross or dash</option><option value="time">Time — for example, bedtime</option><option value="number">Number — up to four digits</option></select>
            <div id="habit-automation">
                <div class="habit-automation-choice mb-3">
                    <input id="habit-auto" class="form-check-input" type="checkbox" ${rules.length ? "checked" : ""}>
                    <span><label for="habit-auto">Fill automatically from other activity</label><button type="button" data-planner-help="automatic" aria-label="Explain automatic habit conditions">?</button></span>
                </div>
                <div id="habit-conditions">
                    <label for="habit-match" class="form-label">Mark successful when</label>
                    <select id="habit-match" class="form-select"><option value="all">All applicable conditions are met</option><option value="any">Any applicable condition is met</option></select>
                    <p class="small text-muted mt-2">Only recurring items scheduled for that date count. If none are scheduled, the result is a dash. You can override an automatic result; a later change in the condition's result replaces your override.</p>
                    <div id="habit-rules"></div>
                    <button id="habit-add-rule" class="btn btn-outline-primary" type="button">+ Add condition</button>
                </div>
            </div>`, `${removalLabel ? `<button type="button" class="btn btn-outline-danger me-auto" id="habit-remove">${removalLabel}</button>` : ""}${cancel}${retired ? "" : saveButton}`, async () => {
            if (retired) return;
            const kind = form.querySelector("#habit-kind").value;
            const next = { ...habit, title: form.querySelector("#habit-name").value.trim(), kind, match: form.querySelector("#habit-match").value, dependencies: kind === "success" && form.querySelector("#habit-auto").checked ? readRules() : [] };
            if (kind === "success" && form.querySelector("#habit-auto").checked && !next.dependencies.length) throw Error("Add at least one condition, or turn automatic filling off.");
            const definitions = clone(book().definitions), index = definitions.findIndex(h => h.id === habit.id);
            if (index < 0) definitions.push(next); else definitions[index] = next;
            await saveBook(definitions,book().title,null,null,null,form.querySelector("#habit-effective-date")?.value || null); dialog.close();
        });
        form.querySelector("#habit-kind").value = habit.kind; form.querySelector("#habit-match").value = habit.match;
        const optionsHtml = (items, selected, label = "Choose…") => `<option value="">${label}</option>` + items.map(item => `<option value="${item.id}" ${String(item.id) === String(selected) ? "selected" : ""}>${esc(item.title || item.name)}</option>`).join("");
        function fields(rule) {
            if (rule.kind === "entry") return `<select class="form-select" data-source required aria-label="Recurring item">${optionsHtml(options.entries.map(e => ({ id: e.id, title: `${e.type === "R" ? "To-do" : e.type === "T" ? "To-do" : "Event"}: ${e.title}${e.isScheduled ? "" : " (not scheduled)"}` })), rule.entryId)}</select>`;
            if (rule.kind === "exercise") return `<select class="form-select" data-source required aria-label="Exercise">${optionsHtml(options.exercises, rule.exerciseId)}</select>`;
            if (rule.kind === "workout") return `<select class="form-select" data-workout aria-label="Workout type">${["any", "strength", "cardio"].map(kind => `<option value="${kind}" ${kind === rule.workoutKind ? "selected" : ""}>${kind === "any" ? "Any workout" : kind === "strength" ? "Strength workout with reps recorded" : "Cardio session with duration recorded"}</option>`).join("")}</select>`;
            const comparisons = rule.kind === "number" ? ["over", "under"] : ["before", "after"];
            return `<select class="form-select" data-source required aria-label="Source habit">${optionsHtml(book().definitions.filter(h => h.kind === rule.kind && h.id !== habit.id), rule.habitId)}</select><select class="form-select" data-comparison aria-label="Comparison">${comparisons.map(c => `<option value="${c}" ${c === rule.comparison ? "selected" : ""}>${c}</option>`).join("")}</select><input class="form-control" data-threshold type="${rule.kind === "time" ? "time" : "text"}" value="${esc(rule.threshold)}" ${rule.kind === "number" ? 'inputmode="decimal" maxlength="7"' : ""} required aria-label="Threshold">`;
        }
        // Rebuild typed dependency values from the current condition controls before a rerender or
        // definition save.
        function readRules() {
            return [...form.querySelectorAll(".habit-rule")].map(row => {
                const kind = row.querySelector("[data-rule-kind]").value, source = row.querySelector("[data-source]")?.value;
                if (kind === "entry") return { kind, entryId: Number(source) };
                if (kind === "exercise") return { kind, exerciseId: Number(source) };
                if (kind === "workout") return { kind, workoutKind: row.querySelector("[data-workout]").value };
                return { kind, habitId: source || null, comparison: row.querySelector("[data-comparison]").value, threshold: row.querySelector("[data-threshold]").value };
            });
        }
        function renderRules() {
            form.querySelector("#habit-rules").innerHTML = rules.map((rule, i) => `<div class="habit-rule" data-index="${i}"><select class="form-select" data-rule-kind aria-label="Condition type">${[["entry", "Repeating to-do or event"], ["number", "Number habit"], ["time", "Time habit"], ["workout", "Workout logged"], ["exercise", "Exercise logged"]].map(([kind, label]) => `<option value="${kind}" ${kind === rule.kind ? "selected" : ""}>${label}</option>`).join("")}</select><button class="btn btn-outline-danger" type="button" data-remove-rule aria-label="Remove condition">×</button><div class="habit-rule-fields">${fields(rule)}</div></div>`).join("");
            form.querySelectorAll("[data-rule-kind]").forEach(select => select.onchange = () => {
                const row = select.closest(".habit-rule"), i = Number(row.dataset.index), kind = select.value;
                // Preserve the other rows before replacing this condition's controls.
                select.value = rules[i].kind; rules = readRules(); rules[i] = { kind, workoutKind: "any" }; renderRules();
            });
            form.querySelectorAll("[data-remove-rule]").forEach(button => button.onclick = () => { rules = readRules(); rules.splice(Number(button.closest(".habit-rule").dataset.index), 1); renderRules(); });
            form.querySelector("#habit-add-rule").disabled = rules.length >= 20;
        }
        function showRules() {
            const success = form.querySelector("#habit-kind").value === "success", automatic = form.querySelector("#habit-auto").checked;
            form.querySelector("#habit-automation").hidden = !success; form.querySelector("#habit-conditions").hidden = !automatic;
            form.querySelectorAll("#habit-conditions input, #habit-conditions select").forEach(el => el.disabled = !success || !automatic);
        }
        form.querySelector("#habit-kind").onchange = showRules; form.querySelector("#habit-auto").onchange = showRules;
        form.querySelector("#habit-add-rule").onclick = () => { rules = readRules(); rules.push({ kind: "entry" }); renderRules(); showRules(); };
        renderRules(); showRules();
        if (retired) {
            form.querySelectorAll("input, select, #habit-add-rule, [data-remove-rule]").forEach(control => control.disabled = true);
        }
        const originalDraft = PlannerEntries.draftSnapshot(form);
        dialog._plannerDirty = () => PlannerEntries.draftSnapshot(form) !== originalDraft;
        if (removalLabel) {
            const remove = form.querySelector("#habit-remove");
            remove.onclick = () => {
                const date = form.querySelector("#habit-effective-date");
                if (!canDelete && !date.reportValidity()) return;
                const effective = canDelete ? null : date.value;
                const message = canDelete
                    ? `Remove "${habit.title}" from this ${template ? "template" : "tracker"}?`
                    : `Stop tracking "${habit.title}" from ${dateText(effective)}? Earlier results are kept.`;
                const prompt = PlannerEntries.confirm(canDelete ? "Delete this habit?" : "Retire this habit?", message, async () => {
                    if (busy) return;
                    const submit = prompt.querySelector("[type=submit]");
                    submit.disabled = true;
                    try {
                        const definitions = book().definitions.filter(h => h.id !== habit.id);
                        const deletion = canDelete && !template ? { deleteUnusedHabitId: habit.id } : null;
                        await saveBook(definitions, book().title, null, null, null, effective, deletion);
                        PlannerEntries.close();
                        dialog.close();
                        const target = root.querySelector(`[data-habit="${habit.id}"]`) || (book().definitions.length ? $("#habit-add") : $("#habit-fresh"));
                        target.focus({ preventScroll: true });
                    } catch (e) {
                        PlannerEntries.error(e.message);
                    } finally {
                        submit.disabled = false;
                    }
                }, removalLabel, true, { local: true, onCancel: () => { if (!busy) PlannerEntries.close(); } });
            };
        }
        if (original && !template && !retired) {
            const addition = habit.effectiveFrom > page.today;
            const retirement = habit.retiredFrom > page.today;
            const cancelFrom = addition ? habit.effectiveFrom : retirement ? habit.retiredFrom : planned > page.today ? planned : null;
            if (cancelFrom && !(canDelete && addition)) {
                const undo = document.createElement("button");
                undo.type = "button";
                undo.className = "btn btn-outline-secondary";
                const kindChange = !!habit.replacesHabitId || book().definitions.some(h => h.replacesHabitId === habit.id && h.effectiveFrom === cancelFrom);
                undo.textContent = kindChange ? "Cancel planned type change" : addition ? "Cancel planned addition" : retirement ? "Cancel planned retirement" : "Cancel planned definition change";
                undo.onclick = async () => {
                    try {
                        await saveBook(book().definitions, book().title, null, null, null, firstChange, { cancelHabitId: habit.id, cancelVersionFrom: cancelFrom });
                        dialog.close();
                    } catch (e) { form.querySelector(".habit-modal-error").textContent = e.message; }
                };
                form.querySelector("footer").prepend(undo);
            }
        }
    }
    // A source preview is a read-only projection. The selected target book/date never changes.
    async function reuseMonth(previousId,recoveredIds=[]) {
        if (busy) return;
        const targetId = book().id, targetMonth = book().month;
        let selected = null, data;
        const picker = modal("Choose this month's setup", '<p>Target: <strong>' + esc(new Date(targetMonth+"T12:00:00Z").toLocaleDateString("en-GB",{timeZone:"UTC",month:"long",year:"numeric"})) + '</strong>. Preview a source below. Definitions and automatic conditions are copied; recorded results are never copied.</p><label for="habit-source" class="form-label">Previous month</label><select id="habit-source" class="form-select"></select><div id="habit-source-preview" class="my-3" aria-live="polite">Loading…</div>', cancel + '<button class="btn btn-primary" type="submit" id="habit-use-setup" disabled>Use this setup</button>', async () => {
            if (!selected || book().id !== targetId || book().definitions.length) return;
            const importEarlierHabitIds=[...picker.querySelectorAll("[data-earlier]:checked")].map(input=>input.value);
            await saveBook([], book().title, null, selected.id, selected.version,null,{importEarlierHabitIds});
            dialog.close();
        });
        const sources = picker.querySelector("#habit-source");
        function preview() {
            const list = data.months;
            selected = list.find(s => s.id === sources.value) || null;
            const summary=picker.querySelector("#habit-source-preview");
            summary.innerHTML = selected
                ? `<h3 class="h5">${esc(selected.month ? dateText(selected.month).replace(/^1 /,"") : selected.title)}</h3><ul>${selected.habits.map(h => `<li>${esc(h.title)} <small class="text-muted">${esc(kindName[h.kind])}${h.automatic ? " · automatic conditions" : ""}</small></li>`).join("")}</ul>`
                : '<p>No eligible sources. Start a fresh set of habits for this month.</p>';
            if(selected?.earlier?.length) {
                const group=document.createElement("fieldset");
                group.innerHTML='<legend class="h6">Also tracked earlier that month</legend>'+
                    selected.earlier.map(h=>'<label class="d-block py-1"><input type="checkbox" data-earlier value="'+esc(h.id)+'"> '+esc(h.title)+' · '+esc(kindName[h.kind])+(h.automatic?' · automatic conditions':'')+'</label>').join("");
                if (selected.id===previousId) group.querySelectorAll("[data-earlier]").forEach(input=>input.checked=recoveredIds.includes(input.value));
                summary.append(group);
            }
            function updateCount(){
                const count=(selected?.habits.length || 0)+summary.querySelectorAll("[data-earlier]:checked").length;
                picker.querySelector("#habit-use-setup").disabled = !count || count>12 || !!book().definitions.length || !page.canEditLayout;
                picker.querySelector("#habit-use-setup").textContent=count>12 ? "Choose up to 12 habits" : "Use this setup";
            }
            summary.onchange=updateCount;
            updateCount();
        }
        function choices() {
            const list = data.months;
            sources.innerHTML = list.map(s => `<option value="${s.id}">${esc(s.month ? new Date(s.month+"T12:00:00Z").toLocaleDateString("en-GB",{timeZone:"UTC",month:"long",year:"numeric"}) : s.title)}</option>`).join("");
            preview();
        }
        sources.onchange = preview;
        try {
            data = await request(`/Habits/SetupSources?year=${targetMonth.slice(0,4)}&month=${Number(targetMonth.slice(5,7))}`);
            if (!picker.open || book().id !== targetId) return;
            choices();
            if (previousId && data.months.some(m => m.id === previousId)) {
                sources.value = previousId;
                preview();
            }
        } catch(e) { picker.querySelector(".habit-modal-error").textContent = e.message; }
    }
    $("#habit-add").onclick = () => editHabit();
    $("#habit-import").onclick = () => reuseMonth();
    $("#habit-fresh").onclick = () => editHabit();
    $("#habit-discard-draft").onclick = () => { sessionStorage.removeItem(definitionKey()); renderRecovery(); };
    $("#habit-review-draft").onclick = () => {
        const stored = JSON.parse(sessionStorage.getItem(definitionKey()) || "null"); if (!stored) return;
        const candidate = stored.definitions.find(h => JSON.stringify(h) !== JSON.stringify(book().definitions.find(b => b.id === h.id)));
        if (candidate) editHabit(candidate.id,candidate);
        else if (stored.importMonthId) reuseMonth(stored.importMonthId,stored.importEarlierHabitIds);
        else if (stored.importTemplateId) error("Choose a previous month or start fresh to replace this retired setup.");
        else error("The saved tracker already reflects these definitions, or this was a removal. Review the tracked habits before discarding the recovery copy.");
    };
    if (!template) $("#habit-edit").onclick = () => { if (busy) return; editing = !editing; render(); };
    else {
        const saveTitle = async () => { if (busy) return; const title = $("#habit-template-title").value.trim(); if (title === book().title) return; try { await saveBook(book().definitions, title); } catch (e) { error(e.message); } };
        $("#habit-template-title").onblur = saveTitle;
        $("#habit-template-title").onkeydown = event => { if (event.key === "Enter") { event.preventDefault(); saveTitle(); } };
        $("#habit-delete-template").onclick = () => modal("Delete this template?", `<p>Delete “${esc(book().title)}”? Months and templates already created from it will keep their copies.</p>`, cancel + '<button class="btn btn-danger" type="submit">Delete template</button>', async () => { await write(`/Habits/Delete/${book().id}`, { expectedVersion: book().version }); location.href = "/Habits/Templates"; });
    }
    // Refresh reads must not replace a newer navigation/editor state; the generation guard discards
    // outdated responses.
    async function load(refresh = false) {
        const mine = ++generation;
        try {
            let result;
            if (template) result = root.dataset.id ? await request(`/Habits/Data/${root.dataset.id}`) : { book: { id: crypto.randomUUID(), month: null, title: "Untitled template", timeZoneId: zone, version: null, definitions: [], records: [] }, today: "", editableFrom: "", canEditLayout: true };
            else result = await request(`/Habits/Month?year=${year}&month=${month}&timeZoneId=${encodeURIComponent(zone)}`);
            if (mine !== generation || refresh && (busy || dialog.open || activeInput || cellMenu)) return;
            if (template && result.book.month) throw Error("This is a monthly tracker. Open it from Habit Tracking → Log.");
            page = result;
            if (!template) {
                year = Number(book().month.slice(0,4)); month = Number(book().month.slice(5,7));
                const earliest = page.navigationFrom || page.firstLoggedDate || page.today;
                if (selectedDay && selectedDay < earliest) selectedDay = earliest;
            }
            render();
            if (!template) history.replaceState(null, "", `/Habits/Log?year=${year}&month=${month}&date=${selectedDay}`);
            status("");

        } catch (e) { if (mine === generation) { error(e.message); status("Unable to load this tracker."); } }
    }
    function renderNavigation() {
        $("#habit-month-navigation").hidden = view !== "month";
        $("#habit-day-navigation").hidden = view !== "day";
        $("#habit-month").value = month; $("#habit-year").value = year;
        $("#habit-year").min = (page.navigationFrom || page.firstLoggedDate || page.today).slice(0,4);
        const first = `${String(year).padStart(4, "0")}-${String(month).padStart(2, "0")}-01`;
        const last = first.slice(0, 8) + String(new Date(year, month, 0).getDate()).padStart(2, "0");
        if (!selectedDay || selectedDay < first || selectedDay > last) selectedDay = page.today >= first && page.today <= last ? page.today : first;
        if (selectedDay < (page.navigationFrom || page.firstLoggedDate || page.today)) selectedDay = page.navigationFrom || page.firstLoggedDate || page.today;
        const picker = $("#habit-day-date"); picker.min = page.navigationFrom || page.firstLoggedDate || page.today; picker.max = "9998-12-31"; picker.value = selectedDay;
        $("#habit-day-previous").disabled = selectedDay <= picker.min; $("#habit-day-next").disabled = selectedDay >= picker.max;
        // Display the authoritative selected month/day once, alongside the matching controls.
        const date = new Date((view === "month" ? first : selectedDay) + "T12:00:00Z").toLocaleDateString("en-GB",
            { timeZone:"UTC", month:"long", year:"numeric", ...(view === "day" ? { weekday:"long", day:"numeric" } : {}) });
        const title = view === "month" ? `${date} Habit tracker` : `Habit tracker — ${date}`;
        $("#habit-heading").textContent = title; document.title = `${title} - Planner App`;
        for (const [id, offset] of [["previous", -1], ["next", 1]]) {
            const date = new Date(year, month - 1 + offset, 1), link = $("#habit-" + id), disabled = date.getFullYear() < 1900 || date.getFullYear() > 9998 ||
                date.getFullYear() * 12 + date.getMonth() < Number((page.navigationFrom || page.firstLoggedDate || page.today).slice(0,4)) * 12 + Number((page.navigationFrom || page.firstLoggedDate || page.today).slice(5,7)) - 1;
            link.href = `/Habits/Log?year=${date.getFullYear()}&month=${date.getMonth() + 1}`;
            link.classList.toggle("disabled", disabled); link.setAttribute("aria-disabled", String(disabled)); link.tabIndex = disabled ? -1 : 0;
        }
    }
    if (!template) {
        root.querySelectorAll("[data-habit-view]").forEach(button => button.onclick = () => {
            if (busy || activeInput) return; view = button.dataset.habitView;
            try { sessionStorage.setItem("planner.habitView", view); } catch { } render();
        });
        const changeDay = async date => {
            if (busy || activeInput || !date || date < "1900-01-01" || date > "9998-12-31") return;
            if (date < (page.navigationFrom || page.firstLoggedDate || page.today)) date = page.navigationFrom || page.firstLoggedDate || page.today;
            const nextYear = Number(date.slice(0, 4)), nextMonth = Number(date.slice(5, 7));
            const changedMonth = nextYear !== year || nextMonth !== month;
            selectedDay = date; year = nextYear; month = nextMonth;
            history.replaceState(null, "", `/Habits/Log?year=${year}&month=${month}&date=${date}`);
            if (changedMonth) { closeCell(); status("Loading tracker…"); await load(); } else render();
        };
        $("#habit-day-date").onchange = event => { if (event.target.checkValidity() && event.target.value) changeDay(event.target.value); };
        $("#habit-day-today").onclick = () => changeDay(page.today);
        for (const [id, offset] of [["previous", -1], ["next", 1]]) $("#habit-day-" + id).onclick = () => {
            const date = new Date(selectedDay + "T12:00:00"); date.setDate(date.getDate() + offset);
            changeDay(`${date.getFullYear()}-${String(date.getMonth()+1).padStart(2,"0")}-${String(date.getDate()).padStart(2,"0")}`);
        };
        for (const [id, offset] of [["previous", -1], ["next", 1]]) $("#habit-" + id).onclick = event => {
            event.preventDefault(); if (event.currentTarget.getAttribute("aria-disabled") === "true") return;
            const date = new Date(year, month - 1 + offset, 1);
            changeDay(`${date.getFullYear()}-${String(date.getMonth()+1).padStart(2,"0")}-01`);
        };
        $("#habit-month-jump").onsubmit = event => {
            event.preventDefault(); if (!event.target.reportValidity()) return;
            changeDay(`${$("#habit-year").value.padStart(4, "0")}-${$("#habit-month").value.padStart(2, "0")}-01`);
        };
        setInterval(() => { if (!document.hidden && !busy && !dialog.open && !activeInput && !cellMenu) load(true); }, 60000);
    }
    window.addEventListener("beforeunload", event => { if (busy || activeInput || dialog.open && dialog._plannerDirty?.()) { event.preventDefault(); event.returnValue = ""; } });
    load();
})();
