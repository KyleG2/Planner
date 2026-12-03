// Planner App/wwwroot/js/routine-navigation.js
// Per-tab routine Back trails and search-filter visibility. Enhances server-rendered local return
// links without nesting ever-longer return URLs; ordinary links remain the fallback when browser
// storage is unavailable.

// Per-tab tokens preserve the return trail without recursively embedding URLs.
(() => {
    const key = "planner.navigation.v1";
    function readTrail() {
        try { return JSON.parse(sessionStorage.getItem(key)) || {}; } catch { return {}; }
    }
    const back = document.querySelector("#routine-back");
    const token = new URLSearchParams(location.search).get("nav");
    const previous = token && readTrail()[token];
    // Validate stored destinations as same-origin planner routes before using them to enhance Back
    // navigation.
    if (back && typeof previous === "string") {
        const url = new URL(previous, location.origin);
        if (url.origin === location.origin && /^\/(Routines\/(Search|Details)(\/|$)|Schedule(\/|$))/i.test(url.pathname)) back.href = url.href;
    }
    document.addEventListener("click", event => {
        if (event.defaultPrevented) return;
        const link = event.target.closest("a[data-routine-link]");
        if (!link) return;
        try {
            const trail = readTrail(), nextToken = crypto.randomUUID();
            trail[nextToken] = location.pathname + location.search;
            // Bound trail storage to the newest 300 entries so repeated navigation cannot grow this
            // tab's return map indefinitely.
            const keys = Object.keys(trail);
            keys.slice(0, Math.max(0, keys.length - 300)).forEach(id => delete trail[id]);
            sessionStorage.setItem(key, JSON.stringify(trail));
            const url = new URL(link.href); url.searchParams.set("nav", nextToken); link.href = url.href;
        } catch { /* Use the server-rendered return URL if storage is disabled. */ }
    });
    // Filter collapse is a per-tab display preference; it does not change the server search query.
    const filters = document.querySelector("#search-filters");
    if (filters) {
        try { filters.open = sessionStorage.getItem("planner.filtersCollapsed") !== "true"; } catch { }
        filters.addEventListener("toggle", () => {
            try { sessionStorage.setItem("planner.filtersCollapsed", String(!filters.open)); } catch { }
        });
    }
})();
