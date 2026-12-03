// Shared contextual explanations: hover/focus on desktop, tap to pin on touch, Escape to dismiss.
(() => {
    "use strict";
    const help = {
        routine: "Regular routines organise steps, containers and linked routines in a planned order. Gym routines contain exercises, sets, weights and rest settings, and can start a workout log. The type is fixed after creation.",
        single: "One action, such as booking a dentist appointment. Choose a date for a one-off to-do, or enable Repeats for a separate completion on each occurrence.",
        list: "A checklist for an occasion or repeated use. Schedule it once or repeatedly; each repeating occurrence has its own checks. Keep it unscheduled to reuse when needed.",
        permanent: "An ongoing checklist, such as a bucket list. Checks stay with the same list. Scheduling a reminder links to that shared checklist rather than making a new copy.",
        recurrence: "Choose weekdays and day categories, or an interval such as every two weeks. Only on combines the weekday and category; In addition to accepts either. Exceptions for specific dates take precedence.",
        automatic: "Automatic success uses the conditions that apply on that date. All requires every applicable condition; Any requires at least one. If none apply, the result is neutral.",
        habitKind: "Success records a tick, cross or neutral dash. Number records a value; Time records a clock time. Changing a monthly habit's kind creates a new habit from your chosen date and keeps its earlier history.",
        dropsets: "Enable per-set weights to record a different weight for each set. Otherwise the same weight applies to every set of this exercise."
    };
    let counter = 0, active;
    const mounted=new Map();
    const mount = root => root.querySelectorAll("[data-planner-help]:not([data-help-ready])").forEach(button => {
        button.dataset.helpReady = "true"; button.type = "button";
        const message = help[button.dataset.plannerHelp] || button.dataset.helpText;
        if (!message) return;
        button.classList.add("planner-help"); button.textContent = "?";
        button.setAttribute("aria-label", button.getAttribute("aria-label") || "Explain this option");
        const popup = document.createElement("span"); popup.className = "planner-help-popup"; popup.id = "planner-help-" + (++counter);
        popup.setAttribute("role", "tooltip"); popup.textContent = message; popup.hidden = true; (button.closest("dialog") || document.body).append(popup);
        mounted.set(button,popup);
        button.setAttribute("aria-describedby", popup.id); let pinned = false, timer;
        const close = () => { pinned = false; popup.hidden = true; if (active?.button === button) active = null; };
        const show = () => {
            if (active?.button !== button) active?.close();
            popup.hidden = false; active = {button,close};
            const box = button.getBoundingClientRect(), size = popup.getBoundingClientRect();
            popup.style.left = Math.max(8, Math.min(box.left, innerWidth - size.width - 8)) + "px";
            popup.style.top = Math.max(8, box.bottom + size.height + 8 > innerHeight ? box.top - size.height - 6 : box.bottom + 6) + "px";
        };
        button.onmouseenter = () => { clearTimeout(timer); show(); };
        button.onmouseleave = () => { if (!pinned && document.activeElement !== button) timer = setTimeout(close, 180); };
        popup.onmouseenter = () => clearTimeout(timer); popup.onmouseleave = () => { if (!pinned && document.activeElement !== button) close(); };
        button.onfocus = show; button.onblur = () => { if (!pinned) close(); };
        button.onclick = event => { event.preventDefault(); event.stopPropagation(); if (pinned) close(); else { pinned = true; show(); } };
    });
    document.addEventListener("keydown", event => { if (event.key === "Escape") active?.close(); });
    document.addEventListener("click", event => { if (!event.target.closest(".planner-help,.planner-help-popup")) active?.close(); });
    window.addEventListener("resize", () => active?.close()); window.addEventListener("scroll", () => active?.close(), true);
    new MutationObserver(() => { if (active && !active.button.isConnected) active.close(); for(const [button,popup] of mounted)if(!button.isConnected){popup.remove();mounted.delete(button);} mount(document); }).observe(document.body, {childList:true,subtree:true});
    window.PlannerHelp = Object.freeze({mount}); mount(document);
})();
