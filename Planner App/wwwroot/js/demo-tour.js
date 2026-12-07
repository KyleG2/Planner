// Optional, browser-local progress. No planner data or personal details are stored here.
(() => {
    "use strict";
    if (document.body.dataset.plannerDemo !== "true") return;
    const owner = document.body.dataset.plannerOwner;
    if (!owner) return;
    const key = "planner.demo-tour.v1", calendarKey = "planner.demo-tour.calendar";
    const steps = ["day", "schedule", "routine", "habit", "print"];
    const fresh = () => ({ version:1, owner, steps:{} });
    let available = true;
    function read() {
        try {
            const raw = localStorage.getItem(key);
            if (!raw) return null;
            const state = JSON.parse(raw);
            return state?.version === 1 && state.owner === owner && state.steps && typeof state.steps === "object" ? state : null;
        } catch { available = false; return null; }
    }
    function write(state) {
        try { localStorage.setItem(key, JSON.stringify(state)); return true; }
        catch { available = false; return false; }
    }
    function clearCalendar() { try { sessionStorage.removeItem(calendarKey); } catch { } }
    function complete(step) {
        if (!steps.includes(step)) return;
        const state = read();
        // A skipped step stays skipped until the visitor chooses to try it again.
        if (!state || state.steps[step] === "completed" || state.steps[step] === "skipped") return;
        state.steps[step] = "completed";
        if (write(state)) render();
    }
    function calendarDaySelected(date) {
        if (!read() || !/^\d{4}-\d{2}-\d{2}$/.test(date || "")) return;
        try { sessionStorage.setItem(calendarKey, JSON.stringify({owner, date, time:Date.now()})); } catch { }
    }
    function calendarDayLoaded(date) {
        try {
            const raw = sessionStorage.getItem(calendarKey);
            if (!raw) return;
            clearCalendar();
            const selected = JSON.parse(raw);
            if (selected.owner === owner && selected.date === date && Date.now() - selected.time >= 0 && Date.now() - selected.time < 60000) complete("schedule");
        } catch { clearCalendar(); }
    }
    const guide = document.querySelector(".demo-guide"), progress = document.querySelector("#demo-tour-progress");
    function render() {
        const state = read();
        const completed = state ? steps.filter(step => state.steps[step] === "completed").length : 0;
        const guideLink = document.querySelector('.demo-session-actions a[href="/Demo/Guide"]');
        if (guideLink) guideLink.textContent = state ? `Things to try (${completed}/5)` : "Things to try";
        if (!guide) return;
        const warning = document.querySelector("#demo-tour-storage");
        warning.hidden = available;
        if (!state) { progress.textContent = ""; return; }
        const skipped = steps.filter(step => state.steps[step] === "skipped").length;
        progress.textContent = `${completed} of 5 completed${skipped ? ` · ${skipped} skipped` : ""}.`;
        for (const card of guide.querySelectorAll("[data-tour-step]")) {
            const step = card.dataset.tourStep, status = state.steps[step];
            let label = card.querySelector(".demo-tour-step-state"), button = card.querySelector(".demo-tour-skip");
            if (!label) { label = document.createElement("span"); label.className = "demo-tour-step-state"; card.append(label); }
            if (!button) {
                button = document.createElement("button"); button.type = "button"; button.className = "btn btn-link demo-tour-skip";
                button.addEventListener("click", () => {
                    const current = read(); if (!current) return;
                    if (current.steps[step] === "skipped") delete current.steps[step];
                    else if (current.steps[step] !== "completed") current.steps[step] = "skipped";
                    if (step === "schedule") clearCalendar();
                    write(current); render();
                });
                card.append(button);
            }
            label.textContent = status === "completed" ? "Completed" : status === "skipped" ? "Skipped" : "Not yet completed";
            button.hidden = status === "completed" || !available;
            button.textContent = status === "skipped" ? "Try this step again" : "Skip this step";
            button.setAttribute("aria-label", `${button.textContent}: ${card.querySelector("h2").textContent}`);
        }
        document.querySelector("#demo-tour-replay").hidden = !available;
    }
    window.PlannerDemoTour = { complete, calendarDaySelected, calendarDayLoaded };
    window.addEventListener("storage", event => { if (event.key === key) render(); });
    if (!guide) { render(); return; }
    if (!read() && available) write(fresh());
    document.querySelector("#demo-tour-replay").addEventListener("click", () => { clearCalendar(); write(fresh()); render(); });
    render();
})();
