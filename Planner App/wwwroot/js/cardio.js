// Planner App/wwwroot/js/cardio.js
// Cardio/Log and Cardio/Previous browser behaviour: session creation, measurements, autosave, draft
// recovery and history. Calls MVC Cardio endpoints, which forward to the API; workouts.css supplies
// its page styles.

(() => {
    const root = document.querySelector("#cardio-app"); if (!root) return;
    const $ = selector => root.querySelector(selector), escape = value => String(value ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
    const error = message => { $("#cardio-error").textContent = message; $("#cardio-error").hidden = !message; };
    // Send writes with the page antiforgery token and retain HTTP status so failures are not
    // mistaken for confirmed saves.
    async function request(url, body) {
        const response = await fetch(url, body === undefined ? {} : { method: "POST", headers: { "Content-Type": "application/json", RequestVerificationToken: $("[name=__RequestVerificationToken]").value }, body: JSON.stringify(body) });
        if (response.status === 401 || response.redirected) throw Error("Your session ended. Sign in again, then reopen this page.");
        if (!response.ok) {
            const problem = await response.json().catch(() => null);
            const failure = Error(problem?.detail || "The request could not be confirmed.");
            failure.status = response.status;
            failure.validationRejected = (response.status === 400 || response.status === 422) && !!(problem?.detail || problem?.errors);
            throw failure;
        }
        return response.json();
    }
    // A session returns to its exact history filter/page or the start screen it came from.
    function sessionUrl(id) {
        return "/Cardio/Log/" + id + "?" + new URLSearchParams({ returnUrl: location.pathname + location.search });
    }
    function updateStartLink() {
        $("[data-cardio-start]").href = "/Cardio/Log?" + new URLSearchParams({ returnUrl: location.pathname + location.search });
    }
    const duration = seconds => seconds == null ? "Not recorded" : `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, "0")}`;
    // Pace is a derived display value in minutes per kilometre; the stored measurements remain
    // duration seconds and kilometres.
    function pace(seconds, km) { if (!seconds || !km) return ""; const value = Math.round(seconds / km); return `${Math.floor(value / 60)}:${String(value % 60).padStart(2, "0")} min/km · ${(km / (seconds / 3600)).toFixed(1)} km/h`; }
    const day = date => new Date(date + "T12:00:00").toLocaleDateString(undefined, { day: "numeric", month: "short", year: "numeric" });
    if (root.dataset.mode === "history") {
        let sequence = 0;
        const activity = $("#cardio-filter-activity");
        const params = new URLSearchParams(location.search);
        const selectedActivity = params.get("activity");
        if (selectedActivity) {
            activity.add(new Option(selectedActivity, selectedActivity));
            activity.value = selectedActivity;
        }
        updateStartLink();
        function clearResults(message) {
            $("#cardio-results").replaceChildren();
            $("#cardio-pages").replaceChildren();
            $("#cardio-history-status").textContent = message;
        }
        activity.onchange = () => {
            sequence++;
            error("");
            clearResults("Filters changed. Select View sessions to see results.");
        };
        async function load(page) {
            const mine = ++sequence;
            const selected = activity.value;
            const context = selected || "All cardio activities";
            error("");
            clearResults(`Loading results for ${context}.`);
            try {
                const data = await request(`/Cardio/Search?activity=${encodeURIComponent(selected)}${page ? "&page=" + page : ""}`);
                if (mine !== sequence) return;
                const query = new URLSearchParams({ page: data.pageNumber });
                if (selected) query.set("activity", selected);
                history.replaceState(null, "", "/Cardio/Previous?" + query);
                updateStartLink();
                $("#cardio-filter-activity").innerHTML = '<option value="">All cardio activities</option>' + data.activities.map(a => `<option value="${escape(a)}">${escape(a)}</option>`).join(""); $("#cardio-filter-activity").value = selected;
                const pageInfo = data.totalPages > 1 ? ` · Page ${data.pageNumber} of ${data.totalPages}` : "";
                $("#cardio-history-status").textContent = `${context} · ${data.totalCount} session${data.totalCount === 1 ? "" : "s"}${pageInfo}${data.totalCount ? " · Newest first" : ""}`;
                $("#cardio-results").innerHTML = data.items.length ? `<div class="session-history-scroll" tabindex="0" role="region" aria-label="Cardio sessions"><table class="table cardio-history session-history-table"><caption class="visually-hidden">Cardio sessions, newest first</caption><thead><tr><th>Date</th><th>Session / activity</th><th>Duration (min:sec)</th><th>Distance (km)</th><th>Average pace / speed</th></tr></thead><tbody>${data.items.map(w => `<tr><td>${day(w.localDate)}</td><td><a href="${escape(sessionUrl(w.id))}">${escape(w.title)}</a><small class="d-block text-muted">${escape(w.activity)}</small></td><td>${duration(w.durationSeconds)}</td><td>${w.distanceKm ?? "—"}</td><td>${pace(w.durationSeconds, w.distanceKm) || "—"}</td></tr>`).join("")}</tbody></table></div>` : '<p class="text-muted">No cardio sessions yet. Start one when you’re ready.</p>';
                PlannerUi.pages($("#cardio-pages"), data.pageNumber, data.totalPages, load);
            } catch (e) {
                if (mine === sequence) {
                    clearResults(`Could not load results for ${context}.`);
                    error(e.message);
                }
            }
        }
        $("#cardio-filter").onsubmit = e => { e.preventDefault(); load(); }; load(params.has("page") ? Number(params.get("page")) : undefined); return;
    }
    // A submitted start is retained until the server confirms its session ID. An uncertain
    // response must retry the same payload, even after the user revisits the page in this tab.
    const startForm = $("#cardio-start");
    if (!root.dataset.id) {
        const key = "planner.cardio.start";
        const activity = $("#start-activity");
        const button = startForm.querySelector("button");
        const hint = $("#cardio-start-status");
        let creating = false;
        let pending;
        try { pending = JSON.parse(sessionStorage.getItem(key)); } catch { }

        function showStart() {
            const unresolved = pending?.activity !== undefined;
            activity.readOnly = creating || unresolved;
            button.disabled = creating;
            button.textContent = creating ? "Starting…" : unresolved ? "Retry start" : "Start session";
            hint.hidden = creating || !unresolved;
            if (unresolved) {
                activity.value = pending.activity;
                hint.textContent = "The start request for “" + pending.activity + "” is unconfirmed. Retry to open the same session.";
            }
        }
        showStart();
        startForm.onsubmit = async event => {
            event.preventDefault();
            if (creating) return;
            error("");
            const body = pending?.activity !== undefined ? pending : {
                creationToken: pending?.creationToken || crypto.randomUUID(),
                activity: activity.value.trim(),
                timeZoneId: Intl.DateTimeFormat().resolvedOptions().timeZone
            };
            // Persist before sending so even a reload between the write and its response can retry.
            try { sessionStorage.setItem(key, JSON.stringify(body)); }
            catch { error("This tab could not keep the start request for retry. Enable session storage and try again."); return; }
            pending = body;
            creating = true;
            showStart();
            try {
                const created = await request("/Cardio/Start", body);
                if (!Number.isSafeInteger(created?.id) || created.id <= 0) throw Error("The server did not confirm a session number.");
                sessionStorage.removeItem(key);
                const returnUrl=root.querySelector(".back-link").getAttribute("href");
                location.assign("/Cardio/Log/"+created.id+"?"+new URLSearchParams({returnUrl}));
            } catch (failure) {
                creating = false;
                if (failure.validationRejected) {
                    // The rejected values may change. Keep the token for this start intent.
                    pending = { creationToken: body.creationToken };
                    try { sessionStorage.setItem(key, JSON.stringify(pending)); }
                    catch { /* A previous stored payload can still retry with this same token. */ }
                }
                showStart();
                error(failure.message);
                if (failure.validationRejected) activity.focus();
            }
        };
        return;
    }

    const form = $("#cardio-fields");
    const status = $("#cardio-status");
    const recovery = $("#cardio-recovery");
    const saveRecovered = $("#cardio-save-recovered");
    const discard = $("#cardio-discard");
    const useDraft = $("#cardio-use-draft");
    const draftKey = "planner.cardio.draft." + root.dataset.id;
    const labels = { title: "Session title", activity: "Activity", started: "Started", minutes: "Minutes",
        seconds: "Seconds", distance: "Distance (km)", notes: "Notes" };
    const fields = Object.keys(labels);
    let session, draft, locked = false, reviewing = false, saving = false, failed = false;
    let debounce, deadline, storageFailed = false;

    function value(name) { return $("#cardio-" + name).value; }
    function snapshot() { return Object.fromEntries(fields.map(name => [name, value(name)])); }
    function updatePace() {
        $("#cardio-pace").textContent = pace(Number(value("minutes")) * 60 + Number(value("seconds")), Number(value("distance")));
    }
    function apply(values) {
        for (const name of fields) $("#cardio-" + name).value = values[name] ?? "";
        updatePace();
    }
    function showSavedSession() {
        const time = new Intl.DateTimeFormat("en-GB", { timeZone: session.timeZoneId, hour: "2-digit", minute: "2-digit", hourCycle: "h23" }).format(new Date(session.startedAtUtc));
        apply({ title: session.title, activity: session.activity, started: time,
            minutes: session.durationSeconds == null ? "" : Math.floor(session.durationSeconds / 60),
            seconds: session.durationSeconds == null ? "" : session.durationSeconds % 60,
            distance: session.distanceKm, notes: session.notes });
    }
    function keepDraft(next) {
        draft = next;
        try {
            if (draft) sessionStorage.setItem(draftKey, JSON.stringify(draft));
            else sessionStorage.removeItem(draftKey);
            storageFailed = false;
        } catch {
            storageFailed = true;
            error("This tab could not update its recovery copy. Copy your inputs before leaving.");
        }
    }
    // A locked or conflicting draft is shown separately from the last acknowledged session.
    // These controls never send a save. A pending request must settle before its draft can be discarded.
    function refreshLock() {
        if (!session) return false;
        if (session.isLocked || Date.now() >= deadline) locked = true;
        if (locked) {
            clearTimeout(debounce);
            showSavedSession();
        }
        if (locked || reviewing) saveRecovered.hidden = true;
        for (const name of fields) $("#cardio-" + name).readOnly = locked || reviewing;
        root.querySelectorAll("[data-distance-step]").forEach(button => button.disabled = locked || reviewing);
        $("#cardio-rename").disabled = locked || reviewing || failed || saving;
        $("#cardio-rename").textContent = locked ? "Rename unavailable (editing window ended)" : "Rename session";
        const until = new Date(session.locksAtUtc).toLocaleString("en-GB", { timeZone:session.timeZoneId,day:"numeric",month:"short",year:"numeric",hour:"2-digit",minute:"2-digit" });
        $("#cardio-lock").textContent = locked ? "The 24-hour editing window has ended."
            : `Editable until ${until} (${session.timeZoneId}). The correction window is 24 hours after creation.`;
        recovery.hidden = !draft || !(locked || reviewing);
        if (!recovery.hidden) {
            $("#cardio-recovered-values").value = fields.map(name => labels[name] + ": " + (draft.fields[name] ?? "")).join("\n");
            useDraft.hidden = locked;
            discard.disabled = saving;
        }
        if (locked || reviewing) {
            if (!draft) status.textContent = "All changes saved.";
            else if (saving) status.textContent = "The last save is awaiting confirmation. Your inputs are available below.";
            else if (locked) status.textContent = "Unconfirmed inputs are available below. They cannot be saved to this locked session.";
            else status.textContent = "The saved session has changed. Review your unconfirmed inputs below.";
        }
        return locked;
    }

    async function save() {
        if (!draft || saving || failed || refreshLock() || reviewing) return;
        if (!form.reportValidity()) { status.textContent = "Check the highlighted field. Changes are unsaved."; return; }
        const submitted = draft;
        const values = submitted.fields;
        const seconds = Number(values.minutes || 0) * 60 + Number(values.seconds || 0);
        if (seconds > 86400) { status.textContent = "Unsaved changes. Duration must be 24 hours or less."; return; }
        saving = true;
        saveRecovered.hidden = true;
        status.textContent = "Saving…";
        try {
            const saved = await request("/Cardio/Save/" + session.id, { expectedVersion: submitted.version,
                title: session.title, activity: values.activity, startedTime: values.started,
                durationSeconds: seconds || null, distanceKm: values.distance === "" ? null : Number(values.distance), notes: values.notes });
            if (saved?.id !== session.id || !saved.version) throw Error("The server did not confirm the save.");
            session = saved; $("#cardio-heading").textContent = session.title;
            error("");
            // Only this exact draft was acknowledged. Newer typing keeps its own fields even if
            // the lock has since replaced the visible inputs with the saved session.
            if (draft === submitted) keepDraft(null);
            else keepDraft({ version: saved.version, fields: draft.fields });
            status.textContent = draft ? "Unsaved changes." : "All changes saved.";
        } catch (failure) {
            failed = true;
            if (failure.status === 423) locked = true;
            error(failure.message);
            status.textContent = "Save unconfirmed. Reload this tab to review your inputs.";
        } finally {
            saving = false;
            if (!refreshLock() && draft && !failed) save();
        }
    }
    // Integer thousandths avoid rounding drift without imposing a coarser input precision.
    form.onsubmit = event => { event.preventDefault(); clearTimeout(debounce); save(); };
    form.oninput = () => {
        if (!session || locked || reviewing) return;
        saveRecovered.hidden = true;
        // Capture the keystroke before checking the clock, including input delivered after a tab wakes.
        keepDraft({ version: session.version, fields: snapshot() });
        if (refreshLock()) return;
        updatePace();
        status.textContent = failed ? "Save unconfirmed. Reload this tab to review your inputs." : "Unsaved changes.";
        clearTimeout(debounce);
        debounce = setTimeout(save, 650);
    };
    form.onchange = () => { clearTimeout(debounce); save(); };
    useDraft.onclick = () => {
        if (refreshLock() || !draft) return;
        reviewing = false;
        apply(draft.fields);
        keepDraft({ version: session.version, fields: draft.fields });
        refreshLock();
        status.textContent = "Recovered inputs are ready to review.";
        saveRecovered.hidden = false;
        $("#cardio-title").focus();
    };
    discard.onclick = () => {
        if (saving) return;
        keepDraft(null);
        reviewing = false;
        failed = false;
        showSavedSession();
        refreshLock();
        if (!storageFailed) error("");
        status.textContent = "Showing the saved session.";
        $("#cardio-title").focus();
    };
    window.addEventListener("beforeunload", event => {
        if (saving || draft && (storageFailed || !locked && !reviewing)) {
            event.preventDefault();
            event.returnValue = "";
        }
    });

    async function open(id) {
        session = await request("/Cardio/Data/" + id);
        // Use the server's remaining edit window so a skewed device clock does not unlock a session.
        const remaining = Date.parse(session.locksAtUtc) - Date.parse(session.serverNowUtc);
        deadline = Date.now() + remaining;
        $("#cardio-menu").hidden = false;
        $("#cardio-heading").textContent = session.title;
        $("#cardio-date").textContent = day(session.localDate);
        showSavedSession();
        try { draft = JSON.parse(sessionStorage.getItem(draftKey)); } catch { }
        status.textContent = "All changes saved.";
        reviewing = !!draft && draft.version !== session.version;
        if (!refreshLock() && draft && !reviewing) {
            apply(draft.fields);
            status.textContent = "Recovered inputs are ready to review.";
            saveRecovered.hidden = false;
        }
        form.hidden = false;
        if (!locked) setTimeout(refreshLock, Math.max(0, deadline - Date.now()));
        document.addEventListener("visibilitychange", () => { if (!document.hidden) refreshLock(); });
    }

    $("#cardio-rename").onclick = () => {
        if (refreshLock() || reviewing || failed) return;
        if (draft || saving) { error("Wait for your measurement changes to save before renaming this session."); return; }
        PlannerEntries.rename("session",session.title,async title => {
            if (refreshLock()) throw Error("The editing window has ended.");
            const values = snapshot();
            const saved = await request("/Cardio/Save/" + session.id,{ expectedVersion:session.version,title,
                activity:values.activity,startedTime:values.started,durationSeconds:session.durationSeconds,distanceKm:session.distanceKm,notes:values.notes });
            session = saved; $("#cardio-heading").textContent = session.title; $("#cardio-title").value = session.title;
            status.textContent = "All changes saved."; return true;
        });
    };
    const dialog = $("#cardio-confirm");
    $("#cardio-delete").onclick = () => {
        if (saving || draft) { error("Resolve your unconfirmed inputs before deleting this session."); return; }
        dialog.showModal();
    };
    $("[data-cancel]").onclick = () => dialog.close();
    $("[data-confirm]").onclick = async () => {
        const button = $("[data-confirm]");
        button.disabled = true;
        try {
            await request("/Cardio/Delete/" + session.id, { expectedVersion: session.version });
            sessionStorage.removeItem(draftKey);
            location.href = "/Cardio/Previous";
        } catch (failure) { dialog.close(); error(failure.message); button.disabled = false; }
    };
    open(Number(root.dataset.id)).catch(failure => error(failure.message));
})();

