// Planner App/wwwroot/js/day-plan.js
// Plans/Day browser view. Uses PlannerTiming.request for daily cards, completion and workout
// opening; the server owns recurrence and locks. day-plan.css styles the cards and timing UI.

(() => {
    "use strict";
    const root = document.querySelector("#day-plan-app"); if (!root) return;
    const $ = s => root.querySelector(s), esc = v => String(v ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
    const navigation = PlannerCalendarNavigation;
    let reminderTarget = new URLSearchParams(location.search).get("item");
    let state, busy = false, sequence = 0, printReady = false;
    // Sequence reads so a slower response for an earlier date cannot replace the user's newer date
    // selection.
    async function load(date, navigate = false) {
        const mine = ++sequence; printReady = false; $("#plan-print").disabled = true; $("#plan-error").hidden = true;
        try {
            const result = await PlannerTiming.request(`/Plans/Data${date ? "?date=" + date : ""}`); if (mine !== sequence) return;
            state = result; $("#plan-date").value = state.date; $("#plan-date").max = state.maxDate; $("#plan-next").disabled = state.date >= state.maxDate; $("#plan-previous").disabled = state.date <= "1900-01-01";
            // Keep an originating calendar month through view/edit switches. Deliberate date
            // navigation selects a new fallback month; Back/Forward reloads the URL's own context.
            const month = navigate ? navigation.monthOf(state.date) : navigation.context(location.search, state.date, state.maxDate);
            $("#plan-calendar").href = navigation.monthUrl(month);
            $("#plan-edit").href = navigation.dayUrl("edit", state.date, month);
            $("#plan-edit-empty").href = $("#plan-edit").href;
            const url = navigation.dayUrl("view", state.date, month);
            if (navigate && location.pathname + location.search !== url) history.pushState(null, "", url);
            else history.replaceState(null, "", url);
            printReady = true; render();
            if (reminderTarget) {
                const card = [...root.querySelectorAll("[data-plan-item]")].find(c=>c.dataset.planItem===reminderTarget);
                reminderTarget = null;
                if (card) {
                    for (let p=card.closest("details");p;p=p.parentElement.closest("details")) p.open=true;
                    card.tabIndex=-1;
                    card.focus({preventScroll:true});
                    card.scrollIntoView({block:"center"});
                    card.classList.add("reminder-target");
                    setTimeout(()=>card.classList.remove("reminder-target"),5000);
                }
            }
            window.PlannerDemoTour?.calendarDayLoaded(state.date);
        } catch (e) { error(e.message); }
    }
    function error(message) { $("#plan-error").textContent = message; $("#plan-error").hidden = false; $("#plan-status").textContent = ""; }
    function card(item) {
        const colour = item.type === "Workout" ? "gym" : item.kind === "R" ? "routine"
            : item.type === "Appointment / event" ? "event"
            : item.type === "Permanent list" ? "todo plan-type-permanent"
            : item.type === "Recurring task" || (!item.itemId && !item.group) ? "todo plan-type-single"
            : "todo plan-type-list";
        const checkLabel = item.type === "Appointment / event" ? `${item.isCompleted ? "Undo attendance for" : "Mark attended"} ${item.title}`
            : `${item.isCompleted ? "Undo" : "Complete"} ${item.title}`;
        const check = item.canCheck
            ? `<label class="plan-check-target" title="${esc(checkLabel)}"><input type="checkbox" class="form-check-input" data-plan-check aria-label="${esc(checkLabel)}" ${item.isCompleted ? "checked" : ""} ${item.isLocked || busy ? "disabled" : ""}></label>`
            : "";
        let completedDate=null;
        if(item.isCompleted&&item.completedAtUtc){
            const parts=Object.fromEntries(new Intl.DateTimeFormat("en-GB",{timeZone:"Europe/London",year:"numeric",month:"2-digit",day:"2-digit"}).formatToParts(new Date(item.completedAtUtc)).map(p=>[p.type,p.value]));
            completedDate=parts.year+"-"+parts.month+"-"+parts.day;
        }
        const metadata = [
            `<span>${esc(item.type === "Workout" ? "Gym routine" : item.type === "Recurring task" || item.type === "To-do" && !item.itemId && !item.group ? "Single to-do" : item.type)}</span>`,
            item.type!=="Appointment / event"&&completedDate&&completedDate>state.date?"<span>Completed later: "+esc(completedDate)+"</span>":"",
            item.time ? `<time>${item.immediatelyAfter ? "Then" : esc(item.time)}</time>` : "",
            item.type==="Appointment / event" ? "<span>"+(item.isCompleted?"Attended":item.origin>state.today?"Upcoming":item.isLocked?"Attendance closed":"Attendance not recorded")+"</span>" :
            item.isCompleted && !item.canCheck ? "<span>Completed</span>" : "",
            item.type!=="Appointment / event" && item.isLocked && !item.isCompleted ? (state.historyStatus==="Captured"?"<span>Captured</span>":"<span>Inactive</span>") : ""
        ].join("");
        const url = new URL(item.url, location.origin);
        if (url.pathname.toLowerCase() === "/schedule/day") {
            const month = navigation.context(location.search, state.date, state.maxDate);
            url.searchParams.set("calendarYear", month.slice(0, 4)); url.searchParams.set("calendarMonth", String(Number(month.slice(5, 7))));
        }
        url.searchParams.set("returnUrl", location.pathname + location.search);
        const action = item.type === "Workout" ? "Open workout" : item.type === "Permanent list" ? "Open list" : "";
        const label = `<strong>${esc(item.title)}</strong>${action ? `<span class="plan-card-action">${action} <span aria-hidden="true">›</span></span>` : ""}`;
        const title = item.type === "Workout"
            ? `<button type="button" class="plan-card-link" data-open-workout>${label}</button>`
            : `<a class="plan-card-link" href="${esc(url.pathname + url.search)}">${label}</a>`;
        return `<article class="plan-card plan-type-${colour} ${item.isCompleted ? "is-complete" : ""}" data-plan-item="${esc(item.key)}">
            ${check ? `<div class="plan-card-check">${check}</div>` : ""}
            <div class="plan-card-content">
                ${metadata ? `<div class="plan-card-meta">${metadata}</div>` : ""}
                ${title}
                ${item.group ? `<small class="plan-card-path">${esc(item.group)}</small>` : ""}
            </div>
        </article>`;
    }
    function render() {
        // Completion timestamp and sequence keep the completed section in its original order.
        const history=$("#plan-history"),captured=state.historyStatus==="Captured",unavailable=state.historyStatus==="Unavailable";
        history.hidden=!captured&&!unavailable;
        history.textContent=unavailable?"No captured history is available for this day. Legacy projected schedules cannot be reconstructed as recorded fact.":
            "Captured daily plan. Later source edits do not change these titles, order or times.";
        $("#plan-edit").hidden=state.date<state.today;
        $("#plan-edit-empty").hidden=$("#plan-edit").hidden;
        $("#plan-print").disabled = busy || !printReady || unavailable;
        const overdue=$("#plan-overdue"),old=state.overdue||[];
        overdue.hidden=!old.length;overdue.querySelector("summary span").textContent="("+old.length+")";
        overdue.querySelector("ul").innerHTML=old.map(item=>'<li><a href="'+esc(item.url+'&returnUrl='+encodeURIComponent(location.pathname+location.search))+'">'+esc(item.title)+'</a> <time>'+esc(item.date)+'</time></li>').join("");
        const done = state.items.filter(item => item.isCompleted)
            .sort((a, b) => (a.completedAtUtc || "").localeCompare(b.completedAtUtc || "") || a.sequence - b.sequence);
        const pending = state.items.filter(item => !item.isCompleted);
        const timed = pending.filter(item => item.time);
        const whenever = pending.filter(item => !item.time);
        function panel(selector, items) {
            const holder = $(selector);
            holder.hidden = items.length === 0;
            holder.querySelector("summary span").textContent = `· ${items.length}`;
            holder.querySelector(".plan-panel-items").innerHTML = items.map(card).join("");
        }
        panel("#plan-timed", timed);
        panel("#plan-whenever", whenever);
        panel("#plan-completed", done);
        $(".day-plan-panels").classList.toggle("has-single-pending-panel", !timed.length || !whenever.length);
        $("#plan-empty").hidden = state.items.length > 0 || unavailable;
        const date = new Date(state.date + "T12:00:00Z").toLocaleDateString("en-GB",
            { timeZone: "UTC", weekday: "long", day: "numeric", month: "long", year: "numeric" });
        $("#plan-title").textContent = `Day Plan — ${date}`;
        document.title = `Day Plan — ${date} - Planner App`;
        $("#plan-status").textContent = "";
    }

    // The server can lock a whole one-off/reusable occurrence when its last task finishes. Require
    // the supplied completion confirmation before submitting that action.
    root.addEventListener("change", async event => {
        if (!event.target.matches("[data-plan-check]")) return;
        const input = event.target, item = state.items.find(i => i.key === input.closest("[data-plan-item]").dataset.planItem), selected = input.checked;
        input.checked = item.isCompleted;
        if (selected && item.confirmCompletion) {
            const modal = document.createElement("dialog"); modal.className = "planner-dialog"; modal.innerHTML = `<h2>Is everything finished?</h2><p>Completing this ${item.itemId ? "list" : "to-do"} locks this occurrence. Future repeating lists start unchecked.</p><div class="dialog-actions"><button class="btn btn-outline-secondary" data-cancel>Cancel</button><button class="btn btn-primary" data-confirm>Confirm completion</button></div>`; document.body.append(modal); modal.addEventListener("close", () => modal.remove()); modal.querySelector("[data-cancel]").onclick = () => modal.close(); modal.querySelector("[data-confirm]").onclick = () => { modal.close(); check(item, selected, true); }; modal.showModal();
        } else check(item, selected, false);
    });
    // Re-fetch the authoritative daily state after a successful check; do not infer all resulting
    // lock/retirement changes in the browser.
    async function check(item, selected, confirm) {
        if (busy) return; busy = true; render();
        try { await PlannerTiming.request("/Plans/Check", { date: state.date, key: item.key, selected, confirm }); if (selected) window.PlannerDemoTour?.complete("day"); await load(state.date); }
        catch (e) { error(e.message); } finally { busy = false; render(); }
    }
    root.addEventListener("click", async event => {
        const button = event.target.closest("[data-open-workout]"); if (!button || busy) return;
        busy = true; button.disabled = true;
        try { const result = await PlannerTiming.request("/Plans/Workout", { date: state.date, key: button.closest("[data-plan-item]").dataset.planItem }); location.href = `/Workouts/Log/${result.id}?returnUrl=${encodeURIComponent(location.pathname + location.search)}`; }
        catch (e) { error(e.message); busy = false; button.disabled = false; }
    });
    // Treat the selected value as a calendar date in UTC, avoiding browser-zone midnight shifts
    // during previous/next navigation.
    function shift(amount) { const day = new Date(state.date + "T12:00:00Z"); day.setUTCDate(day.getUTCDate() + amount); load(day.toISOString().slice(0, 10), true); }
    $("#plan-print").onclick = () => {
        if (!state || busy || !printReady || state.historyStatus === "Unavailable") return;
        if (document.querySelector("dialog[open]")) { error("Finish or cancel the open dialog before printing."); return; }
        const query = new URLSearchParams({ date:state.date, returnUrl:location.pathname + location.search });
        location.href = "/Print/Day?" + query;
    };
    $("#plan-previous").onclick = () => !busy && state && shift(-1); $("#plan-next").onclick = () => !busy && state && shift(1); $("#plan-today").onclick = () => !busy && state && load(state.today, true);
    $("#plan-date-form").onsubmit = e => { e.preventDefault(); if (!busy) load($("#plan-date").value, true); };
    // Refresh time-based activity only while the page is visible and no edit dialog is open.
    setInterval(() => { if (!busy && !document.hidden && !document.querySelector("dialog[open]")) load(state?.date); }, 60000);
    window.addEventListener("popstate", () => load(new URLSearchParams(location.search).get("date")));
    load(new URLSearchParams(location.search).get("date"));
})();
