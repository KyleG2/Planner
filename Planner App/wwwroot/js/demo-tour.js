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
        if (!state || state.steps[step] === "completed") return;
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
        progress.textContent = `${completed} of 5 completed.`;
        for (const card of guide.querySelectorAll("[data-tour-step]")) {
            const step = card.dataset.tourStep, status = state.steps[step];
            let label = card.querySelector(".demo-tour-step-state");
            if (!label) { label = document.createElement("span"); label.className = "demo-tour-step-state"; card.append(label); }
            label.textContent = status === "completed" ? "Completed" : "Not yet completed";
        }
    }
    window.PlannerDemoTour = { complete, calendarDaySelected, calendarDayLoaded };
    window.addEventListener("storage", event => { if (event.key === key) render(); });
    if (!guide) { render(); return; }
    if (!read() && available) write(fresh());
    render();
})();
