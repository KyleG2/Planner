// Planner App/wwwroot/js/workout-rest.js
// PlannerRest countdown helper mounted by workouts.js. Keeps an absolute per-tab deadline across
// page reloads and background-tab delays; workouts.css supplies the floating countdown and ready
// feedback.

(() => {
    "use strict";
    // Use a deadline rather than subtracting ticks: background tabs and a sleeping
    // phone can delay callbacks, but must not make the rest period run longer.
    window.PlannerRest = {
        format(seconds) { return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, "0")}`; },
        // After the countdown reaches zero, show ready feedback for one minute before removing the
        // timer.
        state(deadline, now) {
            if (now >= deadline + 60000) return { phase: "finished", seconds: 0 };
            if (now >= deadline) return { phase: "ready", seconds: 0 };
            return { phase: "countdown", seconds: Math.ceil((deadline - now) / 1000) };
        },
        mount(element, storageKey) {
            let rest, interval, lastPhase;
            const label = element.querySelector("[data-rest-label]"), value = element.querySelector("[data-rest-value]"), announcement = element.querySelector("[data-rest-status]");
            function stop() {
                clearInterval(interval); rest = null; lastPhase = null; element.hidden = true;
                try { sessionStorage.removeItem(storageKey); } catch { }
            }
            // Derive remaining time from the absolute deadline on every update; announce only phase
            // changes instead of every timer tick.
            function update() {
                if (!rest) return;
                const state = PlannerRest.state(rest.deadline, Date.now());
                if (state.phase === "finished") { stop(); return; }
                element.hidden = false; element.classList.toggle("rest-ready", state.phase === "ready");
                label.textContent = rest.label; value.textContent = PlannerRest.format(state.seconds);
                if (state.phase !== lastPhase) announcement.textContent = state.phase === "ready" ? "Rest finished." : "Rest timer started.";
                lastPhase = state.phase;
            }
            function start(seconds, text) {
                if (!Number.isInteger(seconds) || seconds <= 0 || seconds > 2147483647) return;
                stop(); rest = { deadline: Date.now() + seconds * 1000, label: text };
                try { sessionStorage.setItem(storageKey, JSON.stringify(rest)); } catch { }
                update(); interval = setInterval(update, 250);
            }
            element.querySelector("[data-rest-close]").onclick = stop;
            // Restore only a finite, bounded deadline from this tab; a finished rest is discarded by
            // the normal update path.
            try {
                const saved = JSON.parse(sessionStorage.getItem(storageKey));
                if (saved && Number.isFinite(saved.deadline) && typeof saved.label === "string" && saved.deadline <= Date.now() + 2147483647000) {
                    rest = saved; update(); if (rest) interval = setInterval(update, 250);
                }
            } catch { }
            document.addEventListener("visibilitychange", update);
            return { start, stop };
        }
    };
})();
