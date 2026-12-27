// Planner App/wwwroot/js/planner-entries.js
// Shared PlannerEntries forms, dialogs and serialized autosave used by todos.js, schedule-entries.js
// and other editors. MVC Entries endpoints carry definitions/actions to the API; planner-entries.css
// styles the resulting markup.

// Forms and dialogs shared by to-dos and calendar management.
window.PlannerEntries = (() => {
    "use strict";
    const names = { S: "Single to-do", O: "To-do list", R: "To-do list", P: "Permanent list", T: "Single to-do", A: "Appointment / event" };
    const days = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];
    const escape = value => String(value ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
    const date = value => value ? new Date(value + "T12:00:00Z").toLocaleDateString("en-GB", { timeZone: "UTC", day: "numeric", month: "short", year: "numeric" }) : "Not assigned to a date";
    const time = value => value?.slice(0, 5) || "";
    let dialog, busy = false, blocked = false, nextForm = 0;
    function error(message) {
        const box = document.querySelector("#entry-error") || document.querySelector("#schedule-error");
        if (box) { box.textContent = message; box.hidden = !message; }
        if (dialog?.open) dialog.querySelector(".dialog-error").textContent = message;
    }
    // Shared entry requests support JSON results and 204 acknowledgements, retaining failure status
    // for the write/autosave policies.
    async function request(url, body) {
        const response = await fetch(url, body === undefined ? {} : { method: "POST", headers: { "Content-Type": "application/json", RequestVerificationToken: document.querySelector('input[name="__RequestVerificationToken"]').value }, body: JSON.stringify(body) });
        let result; if (response.status !== 204) try { result = await response.json(); } catch { }
        if (!response.ok || response.status !== 204 && result === undefined) {
            const failure = new Error(result?.detail || "The connection was interrupted. Reload to check what was saved before trying again."); failure.status = response.status; throw failure;
        }
        return result;
    }
    // Serialize entry actions and distinguish a successful write from a subsequent refresh failure
    // before allowing further edits.
    async function write(url, body, after) {
        if (busy || blocked) return false;
        busy = true; error("");
        const buttons = [...document.querySelectorAll("[data-entry-write], #todo-edit, .entry-check, .entry-dialog button, .entry-dialog input, .entry-dialog select, .entry-dialog textarea")];
        const previous = buttons.map(b => b.disabled); buttons.forEach(b => b.disabled = true);
        let committed = false;
        try { const result = await request(url, body); committed = true; await after?.(result); return true; }
        // Conflicts, locks, transport failures and server failures block further automatic writes. A
        // correctable validation error leaves the editor available.
        catch (failure) {
            blocked = committed || !failure.status || failure.status >= 500 || [409, 423].includes(failure.status);
            error(committed ? "Your change was saved, but the updated page could not be loaded. Reload this page." : failure.message + (blocked ? " Reload before making further changes." : ""));
            return false;
        } finally { busy = false; buttons.forEach((b, i) => b.disabled = previous[i] || blocked && !b.matches("[data-entry-close]")); }
    }
    let opener;
    function restoreOpener() {
        const visible = node => node?.isConnected && node.getClientRects().length > 0;
        let target = visible(opener) ? opener : opener?.id ? document.getElementById(opener.id) : null;
        if (!visible(target) && opener?.dataset.manageEntries) target = [...document.querySelectorAll("[data-manage-entries]")]
            .find(node => node.dataset.manageEntries === opener.dataset.manageEntries && visible(node));
        const dayGroup = opener?.dataset.dayManage || opener?.closest(".day-entry-section")?.querySelector("[data-day-manage]")?.dataset.dayManage;
        if (!visible(target) && dayGroup) target = [...document.querySelectorAll("[data-day-manage]")]
            .find(node => node.dataset.dayManage === dayGroup && visible(node));
        if (visible(target)) target.focus({ preventScroll:true });
    }
    // Retain the actual nodes so a cancelled child preserves handlers, drafts, pagination and scroll.
    // This also works for the Bootstrap routine-manager content.
    function captureDialog(surface = dialog, focus = document.activeElement) {
        if (!surface || surface === dialog && !dialog.open) return null;
        const nodes = [...surface.childNodes], className = surface.className;
        const scroll = [surface,...surface.querySelectorAll("*")].map(node => [node,node.scrollTop,node.scrollLeft]);
        const cancel = surface._plannerCancel, dirty = surface._plannerDirty;
        return { focus, dirty, restore() {
            surface.replaceChildren(...nodes); surface.className = className;
            surface._plannerCancel = cancel; surface._plannerDirty = dirty;
            if (surface === dialog && !dialog.open) dialog.showModal();
            if (surface === dialog) fitViewport();
            // Re-establish the parent's scroll range after swapping out the shorter confirmation.
            surface.getBoundingClientRect();
            const restoreScroll = () => {
                if (!nodes.every(node => node.parentNode === surface)) return;
                for (const [node,top,left] of scroll) { node.scrollTop = top; node.scrollLeft = left; }
            };
            restoreScroll();
            if (focus?.isConnected) focus.focus({ preventScroll:true });
            requestAnimationFrame(restoreScroll);
        } };
    }
    function focusDialog(target) {
        const preferred = typeof target === "string" ? dialog.querySelector(target) : target;
        (preferred || dialog.querySelector('input:not([type=hidden]):not(:disabled),select:not(:disabled),textarea:not(:disabled),[data-entry-close],button,a'))?.focus({ preventScroll:true });
    }
    function requestClose() {
        if (!busy) {
            if (dialog._plannerCancel) dialog._plannerCancel();
            else dialog.close();
        }
    }
    // Use the visual viewport when a mobile keyboard reduces the available space.
    function fitViewport() {
        const viewport = window.visualViewport;
        document.documentElement.style.setProperty("--planner-viewport-height", `${viewport?.height || innerHeight}px`);
        document.documentElement.style.setProperty("--planner-viewport-top", `${viewport?.offsetTop || 0}px`);
        dialog?.classList.toggle("viewport-compact", (viewport?.height || innerHeight) < 560);
    }
    window.visualViewport?.addEventListener("resize",fitViewport);
    window.visualViewport?.addEventListener("scroll",fitViewport);
    function showDialog(title, content, footer, submit, options = {}) {
        if (!dialog) {
            dialog = document.createElement("dialog"); dialog.className = "planner-dialog entry-dialog"; dialog.setAttribute("aria-labelledby","entry-dialog-title"); document.body.append(dialog);
            dialog.addEventListener("cancel", event => { event.preventDefault(); requestClose(); });
            dialog.addEventListener("keydown", event => {
                if (event.key === "Escape" && !event.defaultPrevented) {
                    event.preventDefault(); requestClose();
                }
            });
            dialog.addEventListener("click", event => {
                const box = dialog.getBoundingClientRect();
                if (event.target === dialog && (event.clientX < box.left || event.clientX > box.right || event.clientY < box.top || event.clientY > box.bottom)) requestClose();
            });
            dialog.addEventListener("close", () => { if (!dialog.open) restoreOpener(); });
        }
        if (!dialog.open) opener = document.activeElement;
        dialog.oncancel = null;
        dialog._plannerCancel = options.onCancel || null;
        dialog._plannerDirty = null;
        dialog.classList.toggle("is-manager",!!options.manager);
        dialog.innerHTML = `<form><h2 id="entry-dialog-title">${escape(title)}</h2>${content}<p class="dialog-error text-danger" role="alert"></p><div class="dialog-actions">${footer}</div></form>`;
        if (options.manager) {
            const close = document.createElement("button");
            close.type = "button";
            close.className = "btn-close";
            close.setAttribute("aria-label","Close");
            close.dataset.entryClose = "";
            dialog.querySelector("h2").append(close);
        }
        dialog.querySelector("form").onsubmit = event => { event.preventDefault(); if (!busy && (!blocked || options.local)) submit?.(); };
        dialog.querySelectorAll("[data-entry-close]").forEach(button => button.onclick = requestClose);
        fitViewport();
        if (!dialog.open) dialog.showModal();
        focusDialog(options.initialFocus); return dialog;
    }
    const cancel = '<button type="button" class="btn btn-outline-secondary" data-entry-close>Cancel</button>';
    const save = '<button class="btn btn-primary" type="submit" data-entry-write>Save</button>';
    function confirm(title, message, action, label = "Confirm completion", danger = false, options = {}) {
        const parent = captureDialog();
        const prompt = showDialog(title, `<p>${escape(message)}</p>`, cancel + `<button class="btn ${danger ? "btn-danger" : "btn-primary"}" type="submit" data-entry-write>${escape(label)}</button>`, action,
            { onCancel:parent ? () => parent.restore() : null, initialFocus:"[data-entry-close]", ...options });
        prompt._plannerDirty = parent?.dirty || null;
        return prompt;
    }
    // A standalone rename is a local draft until explicit Save; focus changes never write.
    function rename(label, value, persist, maxLength = 150) {
        let pending = false, uncertain = false;
        const key="planner.rename."+location.pathname;
        let recovered;try{recovered=JSON.parse(sessionStorage.getItem(key));}catch{}
        if(recovered?.name===value){sessionStorage.removeItem(key);recovered=null;}
        const prompt = showDialog(`Rename ${label}`, `<label class="form-label" for="planner-rename">Name</label><input id="planner-rename" class="form-control" maxlength="${maxLength}" required value="${escape(recovered?.name || value)}">`, cancel + save, async () => {
            const input = prompt.querySelector("#planner-rename"), name = input.value.trim();
            if (uncertain) return;
            if (pending || !name) { input.setCustomValidity(name ? "" : "Enter a name."); input.reportValidity(); return; }
            pending = true;
            sessionStorage.setItem(key,JSON.stringify({label,name,original:value}));
            const controls = [...prompt.querySelectorAll("input,button")]; controls.forEach(c => c.disabled = true);
            try {
                if (await persist(name) !== false) { sessionStorage.removeItem(key); document.querySelector("#rename-recovery")?.remove(); prompt.close(); return; }
                uncertain = blocked;
                prompt.querySelector(".dialog-error").textContent = "The name was not saved. Your draft is still here; review the error and try again.";
            } catch(e) { uncertain=!e.status||e.status>=500||e.status===409; prompt.querySelector(".dialog-error").textContent=e.message+(uncertain?" Reload before retrying; your name change is kept in this tab.":""); }
            finally { pending = false; controls.forEach(c => c.disabled = false); if(uncertain)prompt.querySelector('[type="submit"]').disabled=true; }
        }, { initialFocus:"#planner-rename",local:true });
        prompt.querySelector("#planner-rename").oninput = event => event.target.setCustomValidity("");
        const guard = guardDraft(prompt,() => ({name:prompt.querySelector("#planner-rename").value}),() => { if(!uncertain)sessionStorage.removeItem(key);prompt.close(); },{getDirty:()=>prompt.querySelector("#planner-rename").value!==value});
        prompt._plannerCancel = () => { if (!pending) guard.close(); };
        return prompt;
    }
    try {
        if(sessionStorage.getItem("planner.rename."+location.pathname)){
            const notice=document.createElement("p");notice.id="rename-recovery";notice.className="alert alert-warning";notice.setAttribute("role","status");
            notice.textContent="An unconfirmed name change is kept in this tab. Open Rename to review it; nothing is submitted automatically.";
            document.querySelector("main")?.prepend(notice);
        }
    } catch {}
    // Compare the definition the user can save, with a raw-control fallback for incomplete drafts.
    function draftSnapshot(surface, read) {
        const value = read?.();
        return value ? JSON.stringify(value) : JSON.stringify([...surface.querySelectorAll("input,select,textarea,[aria-pressed]")].map(node =>
            [node.id,node.type === "checkbox" ? node.checked : node.value ?? node.getAttribute("aria-pressed")]));
    }
    function guardDraft(surface, read, leave, { getDirty, confirmDiscard } = {}) {
        const original = draftSnapshot(surface,read);
        const dirty = getDirty || (() => draftSnapshot(surface,read) !== original);
        const close = () => {
            if (!dirty()) { leave(); return; }
            const parent = captureDialog(surface);
            const ask = confirmDiscard || ((discard, keep) => {
                const prompt = confirm("Discard unsaved changes?", "These changes have not been saved. Keep editing to finish them, or discard this draft.", discard, "Discard changes", true,
                    { onCancel:keep, local:true });
                prompt.querySelector("[data-entry-close]").textContent = "Keep editing";
                prompt._plannerDirty = dirty;
            });
            ask(leave, () => parent.restore());
        };
        surface._plannerDirty = dirty; surface._plannerCancel = close;
        return { dirty, close };
    }
    window.addEventListener("beforeunload",event => {
        if (dialog?.open && dialog._plannerDirty?.()) { event.preventDefault(); event.returnValue = ""; }
    });
    // Construct the initial type-specific definition using the server's planning date and calendar
    // version context.
    function blank(type, context) {
        return { type, title: "", date: ["S", "O", "A"].includes(type) ? context.today : null, time: type === "A" ? "09:00" : null,
            endTime: type === "A" ? "10:00" : null, isRecurring: ["R", "T"].includes(type), isScheduled: type !== "P" && type !== "R",
            dayKind: null, weekdayMask: null, weekdayMode: null, sameTimeEveryDay: true, location: null, attendees: null, items: [], times: [] };
    }
    function describe(entry) {
        if (entry.type === "P") return "A permanent list with optional scheduled dates";
        if (!entry.isScheduled) return "Not currently on the schedule";
        if (!entry.isRecurring) return date(entry.date) + (entry.time ? ` · ${time(entry.time)}` : "");
        if (entry.intervalEvery) {
            const unit = { D: "day", W: "week", M: "month", Y: "year" }[entry.intervalUnit];
            return `Every ${entry.intervalEvery} ${unit}${entry.intervalEvery === 1 ? "" : "s"} from ${date(entry.intervalStartDate)}`;
        }
        const category = entry.dayKind === "W" ? "Workdays" : entry.dayKind === "H" ? "Holidays" : "";
        const weekdays = days.filter((_, n) => ((entry.weekdayMask || 0) & (1 << n)) !== 0).join(", ");
        return category && weekdays ? `${category}${entry.weekdayMode === "O" ? ", only on " : ", plus "}${weekdays}` : category || weekdays || "Manually selected dates";
    }
    // Both routine and entry scheduling mount these controls. Switching pattern retains local
    // draft choices, while read() emits exactly one rule and ignores the disabled pattern.
    function mountRecurrence(container, original, context) {
        const prefix = `repeat-${++nextForm}`;
        const field = (name, label, attributes, value) => `<div><label class="form-label" for="${prefix}-${name}">${label}</label><input id="${prefix}-${name}" class="form-control" data-field="${name}" ${attributes} value="${escape(value)}"></div>`;
        container.innerHTML = `<div class="entry-repeat-choice mt-3"><label for="${prefix}-pattern" class="form-label">Repeat pattern</label><select id="${prefix}-pattern" data-field="repeat-pattern" class="form-select"><option value="weekdays">Weekdays &amp; day category</option><option value="interval">Interval</option></select></div>
            <div class="entry-interval entry-recurrence-panel mt-3" hidden><div class="entry-fields">${field("every", "Repeat every", 'type="number" min="1" max="999" step="1" required', original.intervalEvery || 1)}<div><label for="${prefix}-unit" class="form-label">Unit</label><select id="${prefix}-unit" data-field="unit" class="form-select"><option value="D">Days</option><option value="W">Weeks</option><option value="M">Months</option><option value="Y">Years</option></select></div>${field("interval-start", "Starting on", `type="date" min="${original.intervalStartDate && original.intervalStartDate < context.today ? original.intervalStartDate : context.today}" max="${context.maxDate}" required`, original.intervalStartDate || context.today)}</div><p class="small text-muted mt-2">This replaces weekday and workday/holiday rules. Shorter months use their last valid day.</p></div>
            <div class="entry-recurrence"><h3 class="h6">Which days?</h3><label for="${prefix}-kind" class="form-label">Day category</label><select id="${prefix}-kind" data-field="kind" class="form-select"><option value="">No day category</option><option value="W">Workdays</option><option value="H">Holidays</option></select><div class="weekday-picker mt-3" role="group" aria-label="Days of the week">${days.map((day,n) => `<button class="weekday-choice" type="button" data-entry-bit="${1 << n}" aria-pressed="${!!((original.weekdayMask || 0) & (1 << n))}">${day}</button>`).join("")}</div><label for="${prefix}-mode" class="form-label mt-3">Combine the selected days</label><select id="${prefix}-mode" data-field="mode" class="form-select"><option value="O">Only on these weekdays</option><option value="A">In addition to these weekdays</option></select><p class="small text-muted mt-2">Choose a day category, weekdays, or both. Holidays take priority over workdays.</p></div><p class="text-danger mt-2" data-repeat-error role="alert" hidden></p>`;
        const get = name => container.querySelector(`[data-field="${name}"]`);
        get("repeat-pattern").value = original.intervalEvery ? "interval" : "weekdays";
        get("unit").value = original.intervalUnit || "D";
        get("kind").value = original.dayKind || "";
        get("mode").value = original.weekdayMode || "O";
        const mask = () => [...container.querySelectorAll('[data-entry-bit][aria-pressed="true"]')].reduce((n,b) => n | Number(b.dataset.entryBit), 0) || null;
        const picker=container.querySelector(".weekday-picker");
        const join=document.createElement("div");
        join.className="schedule-combine";
        join.innerHTML='<button type="button" data-match="O"><svg width="24" height="18" viewBox="0 0 24 18" aria-hidden="true"><g stroke="currentColor" fill="none"><circle cx="8" cy="9" r="7"/><circle cx="16" cy="9" r="7"/></g><path fill="currentColor" d="M12 3Q6 9 12 15Q18 9 12 3"/></svg> Both</button><button type="button" data-match="A">+ Either</button>';
        picker.before(join);
        get("mode").hidden=get("mode").previousElementSibling.hidden=true;
        for(const button of join.children) button.onclick=()=>{
            get("mode").value=button.dataset.match;
            get("mode").dispatchEvent(new Event("change",{bubbles:true}));
        };
        for(const b of picker.children) {
            b.title=b.textContent;
            b.setAttribute("aria-label",b.title);
            b.textContent=b.title.slice(0,2);
        }
        const weekdays=document.createElement("button");
        weekdays.className="btn btn-link btn-sm";
        weekdays.type="button";weekdays.textContent="Mon–Fri";
        weekdays.onclick=()=>{
            for(const b of picker.children)b.setAttribute("aria-pressed",Number(b.dataset.entryBit)<32);
            weekdays.dispatchEvent(new Event("change",{bubbles:true}));
        };
        picker.after(weekdays);
        let enabled = true;
        const interval = () => enabled && get("repeat-pattern").value === "interval";
        function sync(active = enabled) {
            enabled = active;
            for (const [selector, visible] of [[".entry-repeat-choice",enabled],[".entry-interval",interval()],[".entry-recurrence",enabled && !interval()]]) {
                const panel = container.querySelector(selector);
                panel.hidden = !visible;
                panel.querySelectorAll("input,select,button").forEach(control => control.disabled = !visible);
            }
            get("mode").disabled = !enabled || interval() || !(get("kind").value && mask());
            for(const b of join.children) {
                b.disabled=get("mode").disabled;
                b.setAttribute("aria-pressed",b.dataset.match===get("mode").value);
            }
        }
        container.querySelectorAll("[data-entry-bit]").forEach(button => button.onclick = () => {
            button.setAttribute("aria-pressed", button.getAttribute("aria-pressed") !== "true");
            sync(); button.dispatchEvent(new Event("change", { bubbles:true }));
        });
        container.addEventListener("change", () => sync());
        sync();
        return { sync, read(quiet = false, incomplete = false) {
            const invalid = [...container.querySelectorAll("input,select")].find(control => !control.checkValidity());
            if (invalid && !incomplete) { if (!quiet) invalid.reportValidity(); return null; }
            const dayKind = enabled && !interval() ? get("kind").value || null : null;
            const weekdayMask = enabled && !interval() ? mask() : null;
            const missing = enabled && !interval() && !dayKind && !weekdayMask && !original.dates?.some(d => d.isIncluded);
            if (!quiet) {
                const message = container.querySelector("[data-repeat-error]");
                message.hidden = !missing;
                message.textContent = missing ? "Choose weekdays or a day category." : "";
            }
            if (missing && !incomplete) return null;
            return { dayKind, weekdayMask, weekdayMode:dayKind && weekdayMask ? get("mode").value : null,
                intervalEvery:interval() ? Number(get("every").value) : null,
                intervalUnit:interval() ? get("unit").value : null, intervalStartDate:interval() ? get("interval-start").value : null };
        } };
    }
    // Build one reusable entry-definition editor. Local form state is separate from the saved
    // occurrence/progress returned by the server.
    function mountForm(container, original, context, { hideTitle = false, draftOrder = false, schedulingOnly = false } = {}) {
        hideTitle ||= schedulingOnly;
        const d = structuredClone(original), prefix = `entry-form-${++nextForm}`, isList = ["O", "R", "P"].includes(d.type) && !schedulingOnly;
        const field = (name, label, attributes = "", value = "") => `<div><label for="${prefix}-${name}" class="form-label">${label}</label><input class="form-control" id="${prefix}-${name}" data-field="${name}" ${attributes} value="${escape(value)}"></div>`;
        container.innerHTML = `<div class="entry-definition">
            ${hideTitle ? "" : field("title", ["S","T"].includes(d.type) ? "To-do" : d.type === "A" ? "Appointment or event" : "List name", 'required maxlength="150" autocomplete="off"', d.title)}
            ${(["A","S","T","O","R"].includes(d.type)) ? `<label class="form-check mt-3"><input class="form-check-input" data-field="recurring" type="checkbox" ${d.id && d.type !== "A" ? "disabled" : ""}><span class="form-check-label">Repeats</span> <button type="button" data-planner-help="recurrence" aria-label="Explain recurrence">?</button></label>${d.id && ["S","O"].includes(d.type) ? '<p class="small text-muted">To repeat a one-off item, create a new recurring to-do and keep this record.</p>' : ""}` : ""}
            ${d.type !== "P" ? `<div class="entry-date-row">${field("date", "Date", `type="date" min="${d.date && d.date < context.today ? d.date : context.today}" max="${context.maxDate}"`, d.date)}</div>` : ""}
            ${d.type !== "P" ? '<label class="form-check mt-3"><input class="form-check-input" data-field="scheduled" type="checkbox"><span class="form-check-label">Show on the schedule</span></label>' : ""}
            ${["S", "O", "R", "T", "A"].includes(d.type) ? '<div class="entry-repeat-controls"></div>' : ""}
            ${d.type === "A" ? '<label class="form-check mt-3"><input class="form-check-input" type="checkbox" data-field="all-day"><span class="form-check-label">All day</span></label>' : ""}
            ${["A", "S", "O", "T", "R"].includes(d.type) ? '<label class="form-check entry-same-time mt-3"><input class="form-check-input" type="checkbox" data-field="same"><span class="form-check-label">Use the same times every day</span></label>' : ""}
            ${d.type !== "P" ? `<div class="entry-shared-times entry-fields">${field("time", d.type === "A" ? "Start time" : "Time (optional)", 'type="time"', time(d.time))}${d.type === "A" ? field("end", "End time", 'type="time"', time(d.endTime)) : ""}</div><p class="small text-muted entry-time-note">Times use Europe/London.${d.type === "A" ? " An end before the start means the following day." : ""}</p>` : ""}
            ${["A", "S", "O", "T", "R"].includes(d.type) ? `<div class="entry-week-times" hidden><p class="small text-muted">Each time is used when an occurrence falls on that weekday.</p>${days.map((day, n) => { const t = d.times.find(t => t.weekday === n); return `<div class="entry-week-time ${d.type === "A" ? "" : "single-time"}"><strong>${day}</strong>${field(`start-${n}`, `${day} start`, 'type="time"', time(t?.start || d.time || "09:00"))}${d.type === "A" ? field(`end-${n}`, `${day} end`, 'type="time"', time(t?.end || d.endTime || "10:00")) : ""}</div>`; }).join("")}</div>` : ""}
            ${d.type === "A" ? `<div class="entry-fields">${field("location", "Location (optional)", 'maxlength="250"', d.location)}${field("attendees", "Attendees (optional)", 'maxlength="1000"', d.attendees)}</div>` : ""}
            ${isList ? '<div class="entry-list-editor"><h3 class="h5">To-dos</h3><div class="entry-item-inputs"></div><button type="button" class="editor-add-card" data-add-entry-item>+ Add to-do</button></div>' : ""}
            </div>`;
        const repeatHolder = container.querySelector(".entry-repeat-controls");
        const recurrence = repeatHolder ? mountRecurrence(repeatHolder, d, context) : null;
        const get = name => container.querySelector(`[data-field="${name}"]`);
        container.addEventListener("click", event => {
            if (event.target.closest("[data-add-entry-item], [data-move], [data-remove]")) container.dispatchEvent(new Event("change", { bubbles: true }));
        });
        if (get("recurring")) get("recurring").checked = d.isRecurring;
        if (get("scheduled")) get("scheduled").checked = d.isScheduled;
        if (get("same")) get("same").checked = d.sameTimeEveryDay;
        if (get("all-day")) get("all-day").checked = !!d.isAllDay;
        const recurring = () => get("recurring") ? get("recurring").checked : d.isRecurring;
        const scheduled = () => d.type === "P" ? false : get("scheduled") ? get("scheduled").checked : true;
        const allDay = () => !!get("all-day")?.checked;
        // Switch visible date, recurrence and timing fields according to entry type, interval mode
        // and shared/per-weekday timing.
        function sync() {
            const repeats = recurring(), assigned = scheduled(), same = allDay() || !repeats || !get("same") || get("same").checked;
            const setVisible = (selector, visible) => { const element = container.querySelector(selector); if (element) { element.hidden = !visible; element.querySelectorAll("input,select,button").forEach(i => i.disabled = !visible); } };
            setVisible(".entry-date-row", !repeats && assigned); if (get("date")) get("date").required = !repeats && assigned;
            recurrence?.sync(repeats && assigned);
            setVisible(".entry-same-time", repeats && !allDay()); setVisible(".entry-shared-times", same && !allDay()); setVisible(".entry-week-times", !same); setVisible(".entry-time-note", !allDay());
            if (get("time")) get("time").required = d.type === "A" && same && !allDay();
            if (get("end")) get("end").required = d.type === "A" && same && !allDay();
            container.querySelectorAll(".entry-week-times input").forEach(i => i.required = !same);
        }
        for (const name of ["recurring", "scheduled", "same", "all-day"]) if (get(name)) get(name).onchange = sync;
        // Stable client-generated GUIDs identify checklist items across text edits and reorders;
        // array position only controls display order.
        function addItem(item = { id: crypto.randomUUID(), text: "" }, focus = false) {
            const holder = container.querySelector(".entry-item-inputs");
            if (holder.children.length >= 200) { error("A list can contain up to 200 to-dos."); return; }
            const row = document.createElement("div"); row.className = "entry-item-input"; row.dataset.id = item.id; row.dataset.sortKey = item.id;
            row.innerHTML = `<button type="button" data-drag class="btn btn-sm btn-outline-secondary drag-handle" aria-label="Drag to-do to reorder">⠿</button><label class="visually-hidden" for="${prefix}-item-${item.id}">To-do text</label><input class="form-control" id="${prefix}-item-${item.id}" maxlength="300" required value="${escape(item.text)}" placeholder="What needs doing?"><button type="button" class="btn btn-outline-secondary btn-sm" data-move="-1" aria-label="Move to-do up">↑</button><button type="button" class="btn btn-outline-secondary btn-sm" data-move="1" aria-label="Move to-do down">↓</button><button type="button" class="btn btn-outline-danger btn-sm" data-remove aria-label="Remove to-do">×</button>`;
            row.querySelector("[data-remove]").onclick = () => { row.remove(); orderButtons(); };
            row.querySelectorAll("[data-move]").forEach(button => button.onclick = () => reorderRow(row, [...holder.children].indexOf(row) + Number(button.dataset.move)));
            holder.append(row); orderButtons(); if (focus) row.querySelector("input").focus();
        }
        // Move rows within the draft definition; a timing-enabled list may instead need the shared
        // timing editor to resolve chronological conflicts.
        function reorderRow(row, index) {
            const holder = container.querySelector(".entry-item-inputs");
            if (d.id && window.PlannerTiming && !draftOrder) { container.dispatchEvent(new CustomEvent("planner:entry-reorder", { bubbles: true, detail: { key: "i" + row.dataset.id, index } })); return; }
            const nodes = [...holder.children]; nodes.splice(nodes.indexOf(row), 1); nodes.splice(index, 0, row); nodes.forEach(n => holder.append(n)); orderButtons(); container.dispatchEvent(new Event("change", { bubbles: true }));
        }
        function orderButtons() { [...container.querySelectorAll(".entry-item-input")].forEach(row => { row.querySelector('[data-move="-1"]').disabled = !row.previousElementSibling; row.querySelector('[data-move="1"]').disabled = !row.nextElementSibling; }); }
        if (isList) { d.items.forEach(i => addItem(i)); container.querySelector("[data-add-entry-item]").onclick = () => addItem(undefined, true); }
        if (isList && window.PlannerTiming) { const holder = container.querySelector(".entry-item-inputs"); PlannerTiming.drag(holder, () => [...holder.children], reorderRow); }
        sync();
        return { setTitle(title) { d.title = title; if (get("title")) get("title").value = title; }, read(unassigned = false, quiet = false, incomplete = false) {
            if (unassigned && get("scheduled")) { get("scheduled").checked = false; sync(); }
            const invalid = [...container.querySelectorAll("input,select")].find(i => !i.checkValidity()); if (invalid && !incomplete) { if (!quiet) invalid.reportValidity(); return null; }
            const repeats = recurring(), assigned = scheduled(), same = allDay() || !repeats || !get("same") || get("same").checked;
            const repeat = recurrence?.read(quiet,incomplete); if (recurrence && !repeat && !incomplete) return null;
            const storedType = !d.id && d.type === "S" && repeats ? "T" : !d.id && d.type === "O" && (repeats || !assigned) ? "R" : d.type;
            const result = { type: storedType, title: (get("title")?.value ?? d.title).trim(), date: repeats || storedType === "P" || storedType === "R" ? null : get("date").value || d.date, isRecurring: repeats || storedType === "R", isScheduled: assigned,
                time: same && !allDay() ? get("time")?.value || null : null, endTime: same && !allDay() ? get("end")?.value || null : null, sameTimeEveryDay: same, isAllDay: allDay(),
                ...repeat, location: get("location")?.value.trim() || null, attendees: get("attendees")?.value.trim() || null,
                items: schedulingOnly ? d.items : [...container.querySelectorAll(".entry-item-input")].map(row => ({ id: row.dataset.id, text: row.querySelector("input").value.trim() })),
                times: same ? [] : days.map((_, weekday) => ({ weekday, start: get(`start-${weekday}`).value, end: get(`end-${weekday}`)?.value || null })) };
            if (!incomplete && (!result.title || result.items.some(i => !i.text) || d.type === "A" && !result.isAllDay &&
                (same ? result.time === result.endTime : result.times.some(t => t.start === t.end)))) {
                if (!quiet) error("Enter a title and non-empty to-dos. Appointment start and end times must differ.");
                return null;
            }
            return result;
        } };
    }
    function pages(container, current, total, load) { PlannerUi.pages(container, current, total, load); }
    const autoSaves = new Set();
    // Generic 650ms autosave coordinator. Callers supply a validated snapshot reader and persistence
    // callback; only one request runs at a time.
    function autosave(container, read, persist, status) {
        let last = JSON.stringify(read()), dirty = false, timer, running, failed = false, disposed = false;
        const say = text => { if (status) status.textContent = text; };
        // Compare the acknowledged snapshot with current input. Re-enter after an in-flight save so
        // later typing is sent without losing its changes.
        async function flush() {
            clearTimeout(timer); if (disposed || failed) return false;
            if (running) { await running; return flush(); }
            const value = read(); if (!value) { say("Complete the required fields to save."); return !dirty; }
            const snapshot = JSON.stringify(value); if (snapshot === last) { dirty = false; say("All changes saved."); return true; }
            dirty = true; say("Saving…");
            let rejected = false;
            running = (async () => {
                try { await persist(value); last = snapshot; dirty = JSON.stringify(read()) !== last; say(dirty ? "Saving…" : "All changes saved."); }
                catch (failure) { rejected = true; failed = !failure.status || failure.status >= 500 || [409, 423].includes(failure.status); say(failed ? "Changes could not be confirmed. Reload before editing again." : "Correct the highlighted problem to save."); error(failure.message); const localError = container.closest("dialog")?.querySelector(".dialog-error,.habit-modal-error"); if (localError) localError.textContent = failure.message; }
            })();
            await running; running = null;
            if (failed || rejected) return false;
            return dirty ? flush() : true;
        }
        const change = () => { dirty = true; say("Unsaved changes…"); clearTimeout(timer); timer = setTimeout(flush, 650); };
        container.addEventListener("input", change); container.addEventListener("change", change);
        const state = { flush, dispose() { disposed = true; clearTimeout(timer); container.removeEventListener("input", change); container.removeEventListener("change", change); autoSaves.delete(state); }, get dirty() { return dirty || !!running; } };
        autoSaves.add(state); say("All changes saved."); return state;
    }
    window.addEventListener("beforeunload", event => { if ([...autoSaves].some(s => s.dirty)) { event.preventDefault(); event.returnValue = ""; } });
    return { names, days, escape, date, time, error, request, write, showDialog, confirm, rename, cancel, save, blank, describe, mountForm, mountRecurrence, pages, autosave, captureDialog, guardDraft, draftSnapshot, focusDialog, close: () => dialog?.close(), get busy() { return busy; }, get blocked() { return blocked; } };
})();
