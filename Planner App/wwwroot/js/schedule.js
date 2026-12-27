// Planner App/wwwroot/js/schedule.js
// Calendar and Settings browser controller. Starts from server-rendered schedule JSON, submits
// versioned MVC Schedule edits and retains manual date-selection drafts per tab. Uses Bootstrap
// dialogs and explicit Save/Cancel for calendar preferences.

(() => {
    "use strict";
    const root = document.querySelector("[data-schedule-app]");
    if (!root) return;
    let state = JSON.parse(document.querySelector("#schedule-data").textContent);
    const settingsPage = root.dataset.settings === "true", activeDate = root.dataset.day;
    const $ = selector => root.querySelector(selector);
    const escape = value => String(value ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
    // Date-only values use noon UTC for display/navigation so browser time-zone conversion cannot
    // move them to a neighbouring date.
    const dateObject = value => new Date(value + "T12:00:00Z");
    const formatted = (date, options) => dateObject(date).toLocaleDateString("en-GB", { timeZone: "UTC", ...options });
    const iso = date => date.toISOString().slice(0, 10);
    const weekdays = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];
    const dayNames = mask => weekdays.filter((_, index) => (mask & (1 << index)) !== 0).join(", ");
    const navigation = window.PlannerCalendarNavigation;
    const calendarMonth = activeDate ? navigation.context(location.search, activeDate, state.maxDate) : state.month;
    const monthUrl = date => navigation.monthUrl(date);
    root.addEventListener("click", event => {
        const link = event.target.closest("a.calendar-day");
        if (!link || event.defaultPrevented) return;
        const target = new URL(link.href, location.href);
        window.PlannerDemoTour?.calendarDaySelected(target.searchParams.get("date"));
    });
    const token = $('input[name="__RequestVerificationToken"]').value;
    // Manual selections survive month navigation in this tab and retain the settings version from
    // when selection began.
    const draftKey = "planner.schedule.selection.v1";
    const historyPreferenceKey = "planner.schedule.history-estimates.v1";
    let showEstimates = false;
    try { showEstimates = localStorage.getItem(historyPreferenceKey) === "true"; } catch { }
    let draft = null, busy = false, writeBlocked = false, todayFocusHandled = false;
    const modalElement = $("#schedule-modal");
    const modal = modalElement ? new bootstrap.Modal(modalElement) : null;
    let modalGeneration = 0;
    let modalOpener, modalFocus;

    function notify(message, error = false) {
        if (!error) { window.PlannerToast?.(message); return; }
        for (const selector of ["#schedule-error", "#modal-error"]) {
            const element = $(selector);
            if (element) { element.textContent = message || ""; element.hidden = !message; }
        }
    }
    async function request(url, body) {
        const response = await fetch(url, body === undefined ? {} : {
            method: "POST", headers: { "Content-Type": "application/json", RequestVerificationToken: token }, body: JSON.stringify(body)
        });
        if (!response.ok) {
            let problem; try { problem = await response.json(); } catch { }
            const error = new Error(problem?.detail || "The request could not be completed. Reload to check the latest state before trying again.");
            error.status = response.status; throw error;
        }
        return response.status === 204 ? null : await response.json();
    }
    async function reloadState() {
        const month = state.month;
        state = await request(`/Schedule/Data?year=${month.slice(0, 4)}&month=${Number(month.slice(5, 7))}&includeEstimates=${showEstimates}`);
        render();
    }
    function syncSaveButtons() {
        root.querySelectorAll('[data-save], #manual-save, #refresh-holidays, #settings-form button[type="submit"], #schedule-day-print').forEach(button => {
            button.disabled = busy || writeBlocked || button.dataset.invalid === "true";
        });
        const estimateToggle = $("#history-estimates");
        if (estimateToggle) estimateToggle.disabled = busy || !!draft;
    }
    // The versioned calendar write and its refresh are separate steps. Block uncertain/stale writes
    // and report a committed write accurately if reloading fails.
    async function save(edit, after) {
        if (busy || writeBlocked) return false;
        busy = true; syncSaveButtons(); notify("", true); notify("");
        const controls = [...root.querySelectorAll("#dialog-form input,#dialog-form select,#dialog-form textarea,#dialog-form button")].map(control => [control,control.disabled]);
        controls.forEach(([control]) => control.disabled = true);
        let committed = false;
        try {
            await request("/Schedule/Edit", { expectedVersion: state.settings.version, ...edit });
            committed = true;
            // Clear a committed draft before the read, so a read failure cannot replay it.
            if (draft && edit.action === "Days") clearDraft();
            await reloadState();
            busy = false;
            if (after) await after(); else { clearModalDraft(); modal?.hide(); }
            if (!settingsPage) notify("Changes saved.");
            return true;
        } catch (error) {
            if (committed || !error.status || error.status >= 500 || error.status === 409) writeBlocked = true;
            const message = committed ? "Changes saved, but the updated calendar could not be loaded." : error.message;
            if (settingsPage) $("#settings-save-state").textContent = message;
            else notify(message, true);
            return false;
        } finally {
            busy = false;
            controls.forEach(([control,disabled]) => control.disabled = writeBlocked || disabled);
            syncSaveButtons();
        }
    }
    // Each dialog starts a separate draft and invalidates any still-running picker results.
    function showDialog(title, body, footer, onSubmit) {
        if (modalElement && !modalElement.classList.contains("show")) modalOpener = document.activeElement;
        clearModalDraft();
        modalFocus = null;
        modalGeneration++;
        $(".modal-content").innerHTML = `<form id="dialog-form"><div class="modal-header"><h2 class="modal-title fs-5" id="schedule-modal-title">${escape(title)}</h2><button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Close"></button></div><div class="modal-body"><div class="alert alert-danger" id="modal-error" role="alert" hidden></div>${body}</div><div class="modal-footer">${footer}</div></form>`;
        $("#dialog-form").addEventListener("submit", event => { event.preventDefault(); if (!busy) onSubmit?.(); });
        modal.show(); syncSaveButtons(); queueMicrotask(focusModal);
    }
    const cancelButton = '<button type="button" class="btn btn-outline-secondary" data-bs-dismiss="modal">Cancel</button>';
    const saveButton = '<button type="submit" class="btn btn-primary" data-save>Save</button>';
    // Weekday bits are Monday=1 through Sunday=64, matching ScheduleRules and the stored SQL masks.
    function weekdayButtons(mask) {
        return `<div class="weekday-picker" role="group" aria-label="Days of the week">${weekdays.map((day, i) => `<button type="button" class="weekday-choice" data-bit="${1 << i}" aria-pressed="${!!(mask & (1 << i))}">${day}</button>`).join("")}</div>`;
    }
    function connectWeekdays(onChange = () => {}) {
        $(".weekday-picker").addEventListener("click", event => {
            const button = event.target.closest("[data-bit]"); if (!button) return;
            button.setAttribute("aria-pressed", button.getAttribute("aria-pressed") !== "true"); onChange();
            button.dispatchEvent(new Event("change", { bubbles: true }));
        });
    }
    function selectedMask() { return [...root.querySelectorAll('.weekday-choice[aria-pressed="true"]')].reduce((mask, b) => mask | Number(b.dataset.bit), 0); }
    function clearModalDraft() {
        const content = $(".modal-content");
        if (content) { content._plannerCancel = null; content._plannerDirty = null; }
    }
    function closeModal() { clearModalDraft(); modal.hide(); }
    function focusModal() {
        const content = $(".modal-content");
        const target = modalFocus?.isConnected ? modalFocus
            : content.querySelector(".modal-body input:not([type=hidden]):not(:disabled),.modal-body select:not(:disabled),.modal-footer button:not([type=submit])");
        target?.focus({ preventScroll:true });
    }
    function snapshotModal(focus = document.activeElement) {
        const snapshot = PlannerEntries.captureDialog($(".modal-content"),focus);
        return { restore() {
            snapshot.restore(); modalFocus = focus; modalGeneration++; modal.show(); queueMicrotask(focusModal);
        } };
    }
    function guardModal(read, leave = closeModal) {
        return PlannerEntries.guardDraft($(".modal-content"),read,leave,{ confirmDiscard(discard,keep) {
            showDialog("Discard unsaved changes?", "<p>These changes have not been saved. Keep editing to finish them, or discard this draft.</p>",
                '<button type="button" id="keep-editing" class="btn btn-outline-secondary">Keep editing</button><button type="submit" class="btn btn-danger">Discard changes</button>',discard);
            $("#keep-editing").onclick = keep;
            $(".modal-content")._plannerCancel = keep;
            $(".modal-content")._plannerDirty = () => true;
            modalFocus = $("#keep-editing"); queueMicrotask(focusModal);
        } });
    }
    window.addEventListener("beforeunload",event => {
        if (modalElement?.classList.contains("show") && $(".modal-content")._plannerDirty?.()) {
            event.preventDefault(); event.returnValue = "";
        }
    });
    function describe(routine) {
        if (routine.intervalEvery) return PlannerEntries.describe({ ...routine, type:"R", isScheduled:true, isRecurring:true });
        const kind = routine.dayKind === "W" ? "Workdays" : routine.dayKind === "H" ? "Holidays" : "";
        const days = dayNames(routine.weekdayMask || 0);
        if (!kind && !days) return "One-off dates only";
        if (!days) return kind;
        if (!kind) return days;
        return routine.weekdayMode === "O" ? `${kind}, only on ${days}` : `${kind}, plus every ${days}`;
    }
    function routineCard(routine) {
        const back = activeDate ? navigation.dayUrl("edit", activeDate, calendarMonth) : monthUrl(state.month);
        return `<a class="routine-card routine-card-link routine-card--${routine.typeCode === "Gym" ? "gym" : "regular"}" href="/Routines/Details/${routine.id}?returnUrl=${encodeURIComponent(back)}" data-routine-link><span class="routine-type">${escape(routine.typeCode)}</span><h3>${escape(routine.name)}</h3><p class="routine-card-date">${routine.modifiedOnUtc ? "Last modified" : "Created"}: ${escape((routine.modifiedOnUtc || routine.createdOnUtc).slice(0, 10))}</p></a>`;
    }

    function persistDraft() {
        try { sessionStorage.setItem(draftKey, JSON.stringify(draft)); return true; }
        catch { notify("This browser cannot keep your selection when you change months. Save these changes before navigating away.", true); return false; }
    }
    function clearDraft() { draft = null; try { sessionStorage.removeItem(draftKey); } catch { } }
    // Start a separate calendar-selection draft; it is not persisted until the user saves the
    // selected dates.
    function startManual(kind, changes = {}) {
        draft = { kind, changes, baseVersion: state.settings.version };
        const stored = persistDraft(); clearModalDraft(); modal.hide();
        if (activeDate && stored) location.href = monthUrl(state.month); else render();
    }
    // A key with null/false is an explicit draft choice. Test key presence instead of truthiness
    // before falling back to effective calendar state.
    function currentSelection(day) {
        return Object.hasOwn(draft.changes, day.date) ? draft.changes[day.date] : draft.kind === "H" ? day.manualHoliday : day.isWorkday;
    }
    function render() {
        $("#holiday-warning").textContent = state.bankHolidayWarning || "";
        $("#holiday-warning").hidden = !state.bankHolidayWarning;
        if (settingsPage) {
            $("#bank-sync-status").textContent = state.settings.bankHolidaysLastUpdatedUtc
                ? `Last downloaded: ${new Date(state.settings.bankHolidaysLastUpdatedUtc).toLocaleString("en-GB")}. Published dates available through ${state.settings.bankHolidayThroughYear}.`
                : "No bank-holiday calendar has been downloaded yet.";
            return;
        }
        const estimateWarning = $("#history-estimate-warning");
        if (estimateWarning) estimateWarning.hidden = !!activeDate || !state.days.some(day => day.historyStatus === "Estimated");
        const dayView = !!activeDate && !draft;
        $("#schedule-day-tools").hidden = !dayView;
        if (dayView) {
            $("#schedule-back-month").href = monthUrl(calendarMonth);
            $("#view-day-plan").href = navigation.dayUrl("view", activeDate, calendarMonth);
        }
        $("#schedule-month-navigation").hidden = dayView;
        $("#schedule-day-navigation").hidden = !dayView;
        $("#schedule-month-actions").hidden = dayView;
        $("#day-classification-tools").hidden = !dayView;
        $("#schedule-settings").hidden = dayView;
        $("#manage-plans-control").hidden = !!draft;
        $("#manage-plans-scope").textContent = dayView ? `This day — ${formatted(activeDate, { day:"numeric", month:"long", year:"numeric" })}` : "All dates";
        $("#schedule-legend").hidden = dayView;
        $("#schedule-today").hidden = dayView;
        $("#current-month").href = monthUrl(state.today) + "#calendar-today";
        const title = dayView ? `Edit day plan — ${formatted(activeDate, { weekday: "long", day: "numeric", month: "long", year: "numeric" })}`
            : `${formatted(state.month, { month:"long", year:"numeric" })} Schedule`;
        $("#schedule-title").textContent = title; document.title = `${title} - Planner App`;
        if (dayView) {
            $("#chosen-day").value = activeDate;
            for (const [id, offset] of [["previous", -1], ["next", 1]]) {
                const date = dateObject(activeDate); date.setUTCDate(date.getUTCDate() + offset);
                const value = iso(date), link = $("#" + id + "-day"), disabled = value < "1900-01-01" || value > state.maxDate;
                link.href = navigation.dayUrl("edit", value); link.classList.toggle("disabled", disabled);
                link.setAttribute("aria-disabled", String(disabled)); link.tabIndex = disabled ? -1 : 0;
            }
        }
        const first = dateObject(state.month), previous = new Date(first), next = new Date(first);
        previous.setUTCMonth(previous.getUTCMonth() - 1); next.setUTCMonth(next.getUTCMonth() + 1);
        $("#previous-month").href = monthUrl(iso(previous)); $("#next-month").href = monthUrl(iso(next));
        for (const [selector, disabled] of [["#previous-month", iso(previous) < "1900-01-01"], ["#next-month", iso(next) > state.maxDate]]) {
            $(selector).classList.toggle("disabled", disabled); $(selector).setAttribute("aria-disabled", disabled); $(selector).tabIndex = disabled ? -1 : 0;
        }
        $("#work-pattern").textContent = state.settings.workWeekMask ? `Working week: ${dayNames(state.settings.workWeekMask)}` : "No weekly work pattern set";
        $("#categorise-control").hidden = !!draft; $("#manual-save").hidden = !draft;
        $("#manual-cancel").hidden = !draft; $("#manage-routines").disabled = !!draft;
        $("#manual-instructions").hidden = !draft;
        if (draft) {
            const count = Object.keys(draft.changes).length;
            $("#manual-instructions").textContent = `Selecting ${draft.kind === "H" ? "holidays" : "workdays"}. Click a day to select or deselect it; change months to continue. ${count} date change${count === 1 ? "" : "s"} waiting to save. ${draft.kind === "H" ? "Bank holidays from Settings stay highlighted and cannot be deselected here." : "Holidays take priority and cannot be selected as workdays."}`;
            $("#manual-save").dataset.invalid = String(!count || draft.baseVersion !== state.settings.version);
            if (draft.baseVersion !== state.settings.version) notify("The schedule changed while this selection was open. Cancel selection to load the latest state before selecting days again.", true);
        }
        $("#calendar-view").hidden = !!activeDate && !draft; $("#day-view").hidden = !activeDate || !!draft;
        $("#calendar-grid").innerHTML = state.days.map(day => {
            const selected = draft && currentSelection(day), bankLocked = day.bankHolidayName && state.settings.bankHolidaysAreDaysOff;
            const disabled = !day.canEdit || (draft?.kind === "W" && day.isHoliday) || (draft?.kind === "H" && bankLocked && !day.manualHoliday);
            const preview = navigation.preview(day);
            const dayLabel = navigation.dayLabel(day, preview.total);
            const todayAttributes = day.date === state.today ? 'id="calendar-today" aria-current="date"' : "";
            const classes = `calendar-day ${day.date.slice(0, 7) !== state.month.slice(0, 7) ? "outside-month" : ""} ${day.isHoliday ? "is-holiday" : day.isWorkday ? "is-workday" : ""} ${day.date === state.today ? "is-today" : ""} ${selected ? "is-selected" : ""}`;
            const category = day.historyStatus === "Unavailable" ? "History unavailable" : day.historyStatus === "Estimated" ? "Estimated" : day.isHoliday ? "Holiday" : day.isWorkday ? "Workday" : "";
            const contents = `<div class="calendar-day-top"><span class="day-number">${Number(day.date.slice(-2))}</span>${day.date === state.today ? `<span class="calendar-today-label">Today</span>` : ""}${selected ? '<span class="selection-tick" aria-hidden="true">✓</span>' : ""}</div>${category ? `<span class="day-category">${escape(category)}</span>` : ""}${day.bankHolidayName ? `<span class="bank-name">${escape(day.bankHolidayName)}</span>` : ""}<div class="calendar-routines">${preview.html}</div><span class="compact-count">${preview.total ? `${preview.total} plan${preview.total === 1 ? "" : "s"}` : ""}</span>`;
            if (draft) return `<button type="button" class="${classes}" ${todayAttributes} data-select-date="${day.date}" aria-label="${escape(dayLabel)}" aria-pressed="${!!selected}" ${disabled ? "disabled" : ""}>${contents}</button>`;
            if (day.date > state.maxDate || day.date < "1900-01-01") return `<div class="${classes} unavailable-day">${contents}</div>`;
            return `<a class="${classes}" ${todayAttributes} href="${navigation.dayUrl("view", day.date, state.month)}" aria-label="${escape(dayLabel)}">${contents}</a>`;
        }).join("");
        if (activeDate && !draft) renderDay(); syncSaveButtons();
        // A persistent boundary, Today label and focus identify today without animation.
        if (!activeDate && !draft && !todayFocusHandled && location.hash === "#calendar-today") {
            const today = $("#calendar-today");
            if (today) { todayFocusHandled = true; today.focus({ preventScroll:true }); today.scrollIntoView({ block:"nearest", behavior:"instant" }); }
        }
        document.dispatchEvent(new CustomEvent("planner:schedule-rendered", { detail: { state, activeDate, calendarMonth, selecting: !!draft } }));
    }
    const historyToggle = $("#history-estimates");
    if (historyToggle) {
        historyToggle.checked = showEstimates;
        historyToggle.addEventListener("change", event => {
            try {
                localStorage.setItem(historyPreferenceKey, String(event.target.checked));
                showEstimates = event.target.checked;
                $("#history-setting-status").textContent = "Saved on this browser.";
            } catch {
                event.target.checked = showEstimates;
                $("#history-setting-status").textContent = "This browser could not save the preference.";
            }
        });
        historyToggle.dataset.ready = "true";
    }
    function renderDay() {
        const day = state.days.find(d => d.date === activeDate); if (!day) return;
        const normalWorkday = !!(state.settings.workWeekMask & (1 << ((dateObject(day.date).getUTCDay() + 6) % 7)));
        const resetExplanation = day.isHoliday
            ? "This removes only this date's workday override. This day will remain a holiday, because holidays take priority."
            : "This removes only this date's workday override. Your saved normal working week makes this a " +
                (normalWorkday ? "workday." : "non-workday.");
        $("#day-classification-tools").innerHTML = `${day.bankHolidayName ? `<p class="mt-3">${escape(day.bankHolidayName)}</p>` : ""}
            ${day.canEdit ? `<div class="day-classification"><span>For this date:</span><button class="btn btn-sm btn-outline-secondary" id="toggle-day-holiday">${day.manualHoliday ? "Remove manual holiday" : "Mark as holiday"}</button><button class="btn btn-sm btn-outline-secondary" id="toggle-day-work" ${day.isHoliday ? "disabled" : ""}>${day.isWorkday ? "Set as non-workday" : "Set as workday"}</button>${day.workdayOverride != null ? '<button class="btn btn-sm btn-link" id="reset-day-work" aria-describedby="reset-day-work-help">Use my normal working week for this day</button>' : ""}</div>${day.workdayOverride != null ? `<p id="reset-day-work-help" class="small text-muted">${escape(resetExplanation)} Your normal working week is unchanged.</p>` : ""}` : ""}`;
        $("#day-view").innerHTML = `
            ${day.routines.length ? `<section class="day-entry-section"><h2 class="h4 mb-3">Routines</h2><div class="day-routine-list">${day.routines.map(r => `<div class="day-routine-entry">${routineCard(r)}</div>`).join("")}</div></section>` : ""}
            <p id="day-empty-state" class="schedule-empty" hidden>Nothing planned for this day. Use Manage plans to ${day.canEdit ? "add plans or restore hidden items" : "review its hidden items"}.</p>
            <p id="day-entry-loading" class="small text-muted" role="status">Loading other plans…</p>`;
        if (!day.canEdit) return;
        $("#toggle-day-holiday").onclick = () => save({ action: "Days", kind: "H", dates: [{ date: day.date, selected: !day.manualHoliday }] });
        $("#toggle-day-work").onclick = () => save({ action: "Days", kind: "W", dates: [{ date: day.date, selected: !day.isWorkday }] });
        if ($("#reset-day-work")) $("#reset-day-work").onclick = () => save({ action: "Days", kind: "W", dates: [{ date: day.date, selected: null }] });
    }

    // Holiday ranges are inclusive and converted by the service into one atomic set of date changes.
    function holidaysDialog() {
        showDialog("Set holidays", '<p>Select one or more date ranges. Both the start and end date count as holidays.</p><div id="holiday-ranges"></div><button type="button" class="btn btn-link px-0" id="add-range">+ Add another holiday</button>', '<button type="button" class="btn btn-outline-primary me-auto" id="manual-holidays">Set days manually</button>' + cancelButton + saveButton,
            () => { const ranges = readRanges(); if (ranges) save({ action: "Days", kind: "H", ranges }); });
        let rangeId = 0;
        function addRange() {
            const id = ++rangeId, row = document.createElement("div"); row.className = "holiday-range";
            row.innerHTML = `<div><label for="range-start-${id}" class="form-label">Start date</label><input class="form-control range-start" id="range-start-${id}" type="date" min="${state.today}" max="${state.maxDate}" required></div><div><label for="range-end-${id}" class="form-label">End date</label><input class="form-control range-end" id="range-end-${id}" type="date" min="${state.today}" max="${state.maxDate}" required></div><button type="button" class="btn btn-outline-secondary remove-range" aria-label="Remove holiday range">&times;</button>`;
            row.querySelector(".range-start").onchange = event => { row.querySelector(".range-end").min = event.target.value || state.today; };
            row.querySelector(".remove-range").onclick = () => { if ($("#holiday-ranges").children.length > 1) row.remove(); else row.querySelectorAll("input").forEach(i => i.value = ""); };
            $("#holiday-ranges").append(row);
        }
        function readRanges(allowBlank = false) {
            const rows = [...root.querySelectorAll(".holiday-range")];
            if (allowBlank && rows.every(row => [...row.querySelectorAll("input")].every(i => !i.value))) return [];
            if (!$("#dialog-form").reportValidity()) return null;
            return rows.map(row => ({ start: row.querySelector(".range-start").value, end: row.querySelector(".range-end").value }));
        }
        addRange(); $("#add-range").onclick = addRange;
        guardModal();
        $("#manual-holidays").onclick = () => {
            const ranges = readRanges(true); if (!ranges) return;
            const changes = {};
            for (const range of ranges) for (let date = dateObject(range.start); iso(date) <= range.end; date.setUTCDate(date.getUTCDate() + 1)) changes[iso(date)] = true;
            startManual("H", changes);
        };
    }
    function workdaysDialog() {
        showDialog("Set your working week", '<p>Choose the days you usually work. Holidays take priority over this weekly pattern.</p>' + weekdayButtons(state.settings.workWeekMask) + '<p class="small text-muted mt-3">For an irregular week, Set days manually lets you change individual dates using your currently saved pattern. Save a new weekly pattern first if you want to change both.</p>', '<button type="button" class="btn btn-outline-primary me-auto" id="manual-workdays">Set days manually</button>' + cancelButton + saveButton,
            () => save({ action: "WorkWeek", weekdayMask: selectedMask() }));
        connectWeekdays(); $("#manual-workdays").onclick = () => startManual("W");
        const draft = guardModal(() => ({ action:"WorkWeek",weekdayMask:selectedMask() }));
        $("#manual-workdays").onclick = () => {
            if (draft.dirty()) { notify("Save your working-week pattern before selecting individual dates.",true); return; }
            startManual("W");
        };
    }
    function manageDialog() {
        const day = activeDate ? state.days.find(d => d.date === activeDate) : null;
        const routines = day ? day.routines : state.managedRoutines;
        const editable = !day || day.canEdit;
        const removeLabel = day ? "Hide on this day" : "Remove from schedule";
        const rows = routines.map((r,index) => {
            const back = encodeURIComponent(location.pathname + location.search);
            return `<div class="managed-routine entry-manager-row ${r.typeCode==="Gym"?"gym":"regular"}">
                <div><strong>${escape(r.name)}</strong><small>${escape(r.typeCode)} · ${escape(describe(r))}</small></div>
                ${editable ? `<div class="manage-item-actions">
                    <a class="btn btn-sm btn-outline-secondary" href="/Drafts/Edit?kind=R&sourceId=${r.id}&returnUrl=${back}">Edit routine</a>
                    <button type="button" class="btn btn-sm btn-outline-primary" data-edit-rule="${r.id}" data-index="${index}">Edit schedule</button>
                    <button type="button" class="remove-scheduled" data-remove-schedule="${index}" title="${removeLabel}" aria-label="${removeLabel} — ${escape(r.name)}">×</button>
                </div>` : ""}
            </div>`;
        }).join("");
        const hidden = day?.excludedRoutines || [];
        showDialog("Manage routines", `
            <p class="manager-scope">${day ? PlannerEntries.date(day.date) : "All dates"}${editable ? "" : " · Read only"}</p>
            ${editable ? '<div class="entry-manager-actions"><button class="btn btn-primary" type="button" id="add-scheduled-routine">+ Add existing routine</button><a class="btn btn-outline-primary" href="/Routines/Create">Create a routine</a></div>' : ""}
            ${routines.length>5 ? '<label class="form-label" for="routine-filter">Search by name</label><input type="search" class="form-control" id="routine-filter">' : ""}
            <div class="managed-routines">${rows || `<p class="text-muted my-2">No routines scheduled${day ? " for this day" : ""}.</p>`}
            <p hidden id="routine-no-match">No matches. <button type="button" class="btn btn-link">Clear search</button></p></div>
            ${hidden.length ? `<details class="mt-3"><summary>Hidden on this day (${hidden.length})</summary>${hidden.map(r => `<div class="entry-manager-row"><span>${escape(r.name)}</span>${editable ? `<button class="btn btn-sm btn-outline-primary" type="button" data-restore-occurrence="${r.id}">Restore on this day</button>` : ""}</div>`).join("")}</details>` : ""}`,
            '<button type="button" class="btn btn-outline-secondary" data-bs-dismiss="modal">Done</button>');
        const filter = $("#routine-filter");
        if (filter) {
            filter.oninput = () => {
                const query = filter.value.trim().toLowerCase();
                root.querySelectorAll(".managed-routine").forEach((row,i) => row.hidden = !routines[i].name.toLowerCase().includes(query));
                $("#routine-no-match").hidden = !!$(".managed-routine:not([hidden])");
            };
            $("#routine-no-match button").onclick = () => { filter.value=""; filter.oninput(); filter.focus(); };
        }
        if ($("#add-scheduled-routine")) $("#add-scheduled-routine").onclick = () => picker(ruleDialog);
        root.querySelectorAll("[data-edit-rule]").forEach(button => button.onclick = () => {
            const routine = routines[Number(button.dataset.index)];
            ruleDialog(routine, routine.originDate || activeDate);
        });
        root.querySelectorAll("[data-restore-occurrence]").forEach(button => button.onclick = () => save({ action: "RoutineDates", routineId: Number(button.dataset.restoreOccurrence), dates: [{ date: day.date, selected: null }] }, manageDialog));
        root.querySelectorAll("[data-remove-schedule]").forEach(button => button.onclick = () => {
            const routine = routines[Number(button.dataset.removeSchedule)];
            const parent = snapshotModal(button);
            showDialog(day ? "Hide this routine on this day?" : "Remove routine from schedule?", day ? `<p>Hide <strong>${escape(routine.name)}</strong> on ${formatted(day.date, { day: "numeric", month: "long", year: "numeric" })}? Other dates remain unchanged.</p><p>To permanently delete this routine and its references, open its details and choose Delete Routine.</p>` : `<p>Remove every scheduled date of <strong>${escape(routine.name)}</strong>, including its repeating rule and individual dates?</p><p>The routine remains in your library.</p>`, '<button type="button" class="btn btn-outline-secondary" id="cancel-remove">Cancel</button><button type="submit" class="btn btn-danger" data-save>' + (day ? 'Hide on this day' : 'Remove from schedule') + '</button>', () => save(day ? { action: "RoutineDates", routineId: routine.id, dates: [{ date: routine.originDate || day.date, selected: false }] } : { action: "RemoveRoutine", routineId: routine.id }, manageDialog));
            $("#cancel-remove").onclick = () => parent.restore();
            $(".modal-content")._plannerCancel = () => parent.restore();
            modalFocus = $("#cancel-remove"); queueMicrotask(focusModal);
        });
    }
    // A rule is one explicit draft. Shared controls emit either an interval or weekday/category
    // pattern, leaving existing individual inclusions and exclusions intact.
    function ruleDialog(routine, occurrence = null) {
        closeModal();
        PlannerSchedule.open("R",routine.id,{date:activeDate,occurrence,after:reloadState}).catch(e=>notify(e.message,true));
    }
    function picker(onPick) {
        const parent = snapshotModal();
        showDialog("Choose a routine", '<div class="routine-picker-search"><label for="picker-query" class="form-label">Search your library</label><div class="d-flex gap-2"><input id="picker-query" class="form-control" placeholder="Routine name" maxlength="150"><button class="btn btn-outline-primary" type="submit">Search</button></div></div><div id="picker-results" class="picker-results" aria-live="polite"></div><div id="picker-pages" class="d-flex justify-content-between mt-3"></div>', cancelButton, () => search(1));
        $(".modal-content")._plannerCancel = () => parent.restore();
        const generation = modalGeneration; let latestRequest = 0;
        async function search(page) {
            const requestId = ++latestRequest;
            $("#picker-results").textContent = "Loading routines…";
            try {
                const result = await request(`/Routines/Picker?name=${encodeURIComponent($("#picker-query").value)}&page=${page}`);
                if (generation !== modalGeneration || requestId !== latestRequest) return;
                $("#picker-results").innerHTML = result.items.map(r => `<button type="button" class="picker-routine ${r.typeCode === "Gym" ? "gym" : "regular"}" data-pick="${r.id}"><span class="routine-type">${escape(r.typeCode)}</span><strong title="${escape(r.name)}">${escape(r.name)}</strong><small>${r.modifiedOnUtc ? "Last modified" : "Created"}: ${escape((r.modifiedOnUtc || r.createdOnUtc).slice(0, 10))}</small></button>`).join("") || '<p class="text-muted p-3">No routines found. Create one in the routine library first.</p>';
                root.querySelectorAll("[data-pick]").forEach(button => button.onclick = () => onPick(result.items.find(r => r.id === Number(button.dataset.pick))));
                PlannerUi.pages($("#picker-pages"), page, result.totalPages, search);
            } catch (error) { if (generation === modalGeneration && requestId === latestRequest) { $("#picker-results").textContent = ""; notify(error.message, true); } }
        }
        PlannerUi.liveSearch($("#picker-query"),()=>search(1),()=>latestRequest++);
        search(1);
    }

    if (settingsPage) {
        $("#bank-region").value = state.settings.bankHolidayRegion;
        const form = $("#settings-form"), status = $("#settings-save-state");
        const readSettings = () => ({ action:"Settings", bankHolidaysAreDaysOff:$("#bank-days-off").checked, bankHolidayRegion:$("#bank-region").value });
        let savedSettings = JSON.stringify(readSettings()), leaving = false;
        const dirty = () => JSON.stringify(readSettings()) !== savedSettings;
        const updateStatus = () => { status.textContent = dirty() ? "Unsaved changes. Select Save settings to apply them." : "All changes saved."; };
        form.addEventListener("change", updateStatus);
        // Preference fields form one draft. A holiday-cache refresh must never commit that draft.
        form.onsubmit = async event => {
            event.preventDefault(); if (busy || writeBlocked || !form.reportValidity()) return;
            if (!dirty()) { updateStatus(); return; }
            const edit = readSettings(), fields = [...form.querySelectorAll("input,select")];
            fields.forEach(field => field.disabled = true); $("#settings-cancel").setAttribute("aria-disabled","true");
            status.textContent = "Saving settings…";
            try {
                const saved = await save(edit, () => { savedSettings = JSON.stringify(edit); });
                if (saved) status.textContent = "All changes saved.";
                else if (writeBlocked) {
                    const refresh = document.createElement("button");
                    refresh.type="button";refresh.className="btn btn-sm btn-outline-secondary";
                    refresh.textContent="Check saved settings";
                    refresh.onclick=async()=>{
                        refresh.disabled=true;
                        try {
                            await reloadState();
                            savedSettings=JSON.stringify({action:"Settings",bankHolidaysAreDaysOff:state.settings.bankHolidaysAreDaysOff,bankHolidayRegion:state.settings.bankHolidayRegion});
                            $("#bank-days-off").checked=edit.bankHolidaysAreDaysOff;
                            $("#bank-region").value=edit.bankHolidayRegion;
                            writeBlocked=false;fields.forEach(field=>field.disabled=false);syncSaveButtons();updateStatus();
                        }catch(error){status.textContent=error.message;status.append(" ",refresh);refresh.disabled=false;}
                    };
                    status.append(" ", refresh);
                } else status.append(" Correct the value and select Save settings to retry.");
            } finally {
                fields.forEach(field => field.disabled = writeBlocked);
                $("#settings-cancel").removeAttribute("aria-disabled");
            }
        };
        // In-app navigation offers the same keep/discard choice as editing dialogs. Browser
        // reload/close uses the browser's own warning so an unsaved page draft is not lost silently.
        document.addEventListener("click", event => {
            const link = event.target.closest("a[href]");
            if (!link || event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey ||
                link.hasAttribute("download") || (link.target && link.target !== "_self") || link.getAttribute("href").startsWith("#")) return;
            if (busy) { event.preventDefault(); return; }
            if (!dirty()) return;
            event.preventDefault();
            const prompt = PlannerEntries.confirm("Discard unsaved settings?", "These calendar preferences have not been saved. Keep editing to finish them, or discard your changes.",
                () => { leaving = true; PlannerEntries.close(); location.href = link.href; }, "Discard changes", true,
                { local:true, onCancel:() => PlannerEntries.close() });
            prompt.querySelector("[data-entry-close]").textContent = "Keep editing";
        });
        window.addEventListener("beforeunload", event => {
            if (!leaving && (dirty() || busy)) { event.preventDefault(); event.returnValue = ""; }
        });
        $("#refresh-holidays").onclick = async () => {
            if (dirty()) { status.textContent = "Save settings or cancel your changes before refreshing bank holidays."; return; }
            if (busy || writeBlocked) return;
            busy = true; syncSaveButtons(); notify("", true);
            try { const result = await request("/Schedule/RefreshBankHolidays", {}); await reloadState(); notify(result.warning || "Bank holidays refreshed.", !!result.warning); }
            catch (error) { writeBlocked = true; notify(error.message, true); }
            finally { busy = false; syncSaveButtons(); }
        };
    } else {
        try {
            const stored = JSON.parse(sessionStorage.getItem(draftKey));
            if (stored && ["H", "W"].includes(stored.kind) && typeof stored.baseVersion === "string" && stored.changes && typeof stored.changes === "object") draft = stored;
        } catch { }
        root.querySelector('[data-action="holidays"]').onclick = holidaysDialog;
        root.querySelector('[data-action="workdays"]').onclick = workdaysDialog;
        root.querySelector('[data-action="manage"]').onclick = () => {
            $("#manage-plans-toggle").focus(); manageDialog();
        };
        $("#calendar-grid").onclick = event => {
            const button = event.target.closest("[data-select-date]"); if (!button || button.disabled || !draft || busy) return;
            const day = state.days.find(d => d.date === button.dataset.selectDate);
            const selected = !currentSelection(day), original = draft.kind === "H" ? day.manualHoliday : day.isWorkday;
            if (selected === original) delete draft.changes[day.date]; else draft.changes[day.date] = selected;
            persistDraft(); render();
            root.querySelector(`[data-select-date="${day.date}"]`)?.focus();
        };
        $("#manual-save").onclick = () => save({ action: "Days", kind: draft.kind, expectedVersion: draft.baseVersion, dates: Object.entries(draft.changes).map(([date, selected]) => ({ date, selected })) });
        $("#manual-cancel").onclick = () => {
            clearDraft();
            if (writeBlocked) { location.reload(); return; }
            notify("", true); render();
        };
        // Keep the native month picker and its submitted values at phone widths.
        const compactMonths = matchMedia("(max-width: 389px)");
        const monthLabels = [...$("#chosen-month").options].map(option=>option.text);
        function fitMonths() {
            [...$("#chosen-month").options].forEach((option,i)=>{
                option.text = compactMonths.matches ? monthLabels[i].slice(0,3) : monthLabels[i];
                option.setAttribute("aria-label",monthLabels[i]);
            });
        }
        fitMonths();
        compactMonths.addEventListener("change",fitMonths);
        $("#month-jump").onsubmit = event => {
            const chosen = `${$("#chosen-year").value.padStart(4, "0")}-${$("#chosen-month").value.padStart(2, "0")}-01`;
            if (chosen > state.maxDate) { event.preventDefault(); notify("Choose a month within the next 24 months.", true); }
        };
    }
    if (modalElement) {
        modalElement.addEventListener("hide.bs.modal", event => {
            if (busy) { event.preventDefault(); return; }
            const cancel = $(".modal-content")._plannerCancel;
            if (cancel) { event.preventDefault(); cancel(); return; }
            modalGeneration++;
        });
        modalElement.addEventListener("shown.bs.modal",focusModal);
        modalElement.addEventListener("hidden.bs.modal",() => {
            const target = modalOpener?.getClientRects().length ? modalOpener
                : modalOpener?.id ? document.getElementById(modalOpener.id)
                : modalOpener?.closest(".dropdown")?.querySelector('[data-bs-toggle="dropdown"]');
            target?.focus({ preventScroll:true });
        });
    }
    // The day editor prints saved content through the same preview as the view screen. Do not
    // leave an in-flight, uncertain or open-dialog change behind when printing or finishing edit.
    function canLeaveDayEditor() {
        if (!activeDate || draft || busy || writeBlocked || window.PlannerEntries?.busy || window.PlannerEntries?.blocked
            || window.PlannerInlineTiming?.dirty || window.PlannerInlineTiming?.blocked) {
            notify("Finish saving or resolve the unconfirmed change before leaving the day editor.", true); return false;
        }
        if (document.querySelector("dialog[open], .modal.show")) {
            notify("Save or cancel the open dialog before leaving the day editor.", true); return false;
        }
        return true;
    }
    $("#schedule-day-print")?.addEventListener("click", () => {
        if (!canLeaveDayEditor()) return;
        const query = new URLSearchParams({ date:activeDate, returnUrl:location.pathname + location.search });
        location.href = "/Print/Day?" + query;
    });
    $("#view-day-plan")?.addEventListener("click", event => { if (!canLeaveDayEditor()) event.preventDefault(); });
    Object.defineProperties(window.PlannerSchedule, {
        reload: { value: reloadState, configurable: true },
        state: { get() { return state; }, configurable: true },
        selecting: { get() { return !!draft; }, configurable: true }
    });
    render();
    if (!settingsPage && !activeDate && showEstimates) reloadState().catch(error => notify(error.message, true));
})();
