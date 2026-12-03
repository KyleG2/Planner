// Planner App/wwwroot/js/workouts.js
// Strength workout start/log/history browser controller. Uses MVC Workouts endpoints,
// PlannerExerciseCatalogue and PlannerRest. Maintains a local editable model, serializes snapshot
// saves and preserves unconfirmed inputs for review.

(() => {
    "use strict";
    const root = document.querySelector("#workout-app");
    if (!root) return;
    const initial = JSON.parse(document.querySelector("#workout-bootstrap").textContent);
    const $ = selector => root.querySelector(selector);
    const escape = value => String(value ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
    const localDate = date => new Date(date + "T12:00:00Z").toLocaleDateString("en-GB", { day: "numeric", month: "short", year: "numeric", timeZone: "UTC" });
    const duration = (start, finish, locked = false) => finish ? `${Math.max(0, Math.round((new Date(finish) - new Date(start)) / 60000))} min` : locked ? "Finish not recorded" : "In progress";
    const token = $('input[name="__RequestVerificationToken"]')?.value;
    async function request(url, body) {
        const response = await fetch(url, body === undefined ? {} : { method: "POST", headers: { "Content-Type": "application/json", RequestVerificationToken: token }, body: JSON.stringify(body) });
        let result; try { result = await response.json(); } catch { }
        if (!response.ok || result === undefined) { const error = new Error(result?.detail || "The connection was interrupted. Reload to check which changes were saved before trying again."); error.status = response.status; throw error; }
        return result;
    }
    function showError(message) { $("#workout-error span").textContent = message; $("#workout-error").hidden = !message; if ($(".workout-dialog-error")) $(".workout-dialog-error").textContent = message; }
    function notice(message) { if ($("#workout-notice")) { $("#workout-notice").textContent = message; $("#workout-notice").hidden = !message; } }
    const dialog = $("#workout-dialog");
    let dialogBusy = false, dialogGeneration = 0;
    function showDialog(title, body, footer, submit) {
        dialogGeneration++;
        dialog.innerHTML = `<form><h2 id="workout-dialog-title">${escape(title)}</h2>${body}<p class="workout-dialog-error text-danger" role="alert"></p><div class="dialog-actions">${footer}</div></form>`;
        dialog.querySelector("form").onsubmit = event => { event.preventDefault(); if (!dialogBusy) submit?.(); };
        dialog.querySelectorAll("[data-dialog-close]").forEach(button => button.onclick = () => { if (!dialogBusy) dialog.close(); });
        if (!dialog.open) dialog.showModal();
        dialog.querySelector("input,select,button")?.focus();
    }
    const cancel = '<button type="button" class="btn btn-outline-secondary" data-dialog-close>Cancel</button>';
    if (dialog) { dialog.addEventListener("cancel", event => { if (dialogBusy) event.preventDefault(); }); dialog.addEventListener("close", () => dialogGeneration++); }
    // Preserve the exact source route, filters and page for each session link.
    function workoutUrl(id) {
        const source = new URL(location.href);
        if (/^\/Workouts\/Log\/?$/i.test(source.pathname)) source.searchParams.set("kind", "strength");
        const query = new URLSearchParams({ returnUrl: source.pathname + source.search });
        return `/Workouts/Log/${id}?${query}`;
    }
    function updateStartLink() {
        const link = $("[data-workout-start]");
        if (link) link.href = "/Workouts/Log?" + new URLSearchParams({ kind: "strength", returnUrl: location.pathname + location.search });
    }
    function sessionCard(workout, choosingTemplate = false) {
        const title = escape(workout.title);
        const date = localDate(workout.localDate);
        const status = workout.isLocked ? "Read only" : workout.isFinalized ? "Finished"
            : choosingTemplate ? "In progress" : "Continue logging";
        const elapsed = choosingTemplate && workout.finishedAtUtc
            ? ` · ${duration(workout.startedAtUtc, workout.finishedAtUtc)}` : "";
        const body = `<span class="session-card-details"><strong>${title}</strong><span>${date}${elapsed}</span></span><span class="badge text-bg-light">${status}</span>`;
        return choosingTemplate
            ? `<button type="button" class="workout-picker-row session-card" data-previous="${workout.id}">${body}</button>`
            : `<a class="recent-workout session-card" href="${escape(workoutUrl(workout.id))}">${body}</a>`;
    }
    // Paginated template selection captures its dialog generation so late search results cannot
    // overwrite another open prompt.
    async function previousPicker(chosen) {
        showDialog("Use a previous workout", '<label for="previous-workout-search" class="form-label">Workout name</label><div class="d-flex gap-2"><input id="previous-workout-search" class="form-control" maxlength="150"><button class="btn btn-outline-primary" type="submit">Search</button></div><div id="previous-workout-results" class="workout-picker-results"></div><div id="previous-workout-pages"></div>', cancel, () => load(1));
        const generation = dialogGeneration; let sequence = 0;
        async function load(page) {
            const mine = ++sequence; $("#previous-workout-results").textContent = "Loading workouts…";
            try {
                const result = await request(`/Workouts/Search?name=${encodeURIComponent($("#previous-workout-search").value)}&page=${page}`);
                if (generation !== dialogGeneration || mine !== sequence) return;
                $("#previous-workout-results").innerHTML = result.items.map(w => sessionCard(w, true)).join("") || '<p class="text-muted">No workouts found.</p>';
                root.querySelectorAll("[data-previous]").forEach(button => button.onclick = () => chosen(result.items.find(w => w.id === Number(button.dataset.previous))));
                PlannerUi.pages($("#previous-workout-pages"), page, result.totalPages, load);
            } catch (error) { if (generation === dialogGeneration && mine === sequence) { $("#previous-workout-results").textContent = ""; showError(error.message); } }
        }
        await load(1);
    }
    function routinePicker(selected) {
        const routines = initial.options.routines.filter(r => r.isAvailable);
        showDialog("Choose a gym routine", '<label for="gym-routine-search" class="form-label">Find a routine</label><input type="search" id="gym-routine-search" class="form-control" placeholder="Routine name"><div class="workout-picker-results" id="gym-routine-results"></div>', cancel);
        const render = () => {
            const query = $("#gym-routine-search").value.toLowerCase();
            $("#gym-routine-results").innerHTML = routines.filter(r => r.name.toLowerCase().includes(query)).map(r => `<button type="button" class="workout-picker-row routine-card--gym" data-gym="${r.id}"><strong title="${escape(r.name)}">${escape(r.name)}</strong></button>`).join("") || '<p class="text-muted">No gym routines found. Create one in your routine library, or start a workout from scratch.</p>';
            root.querySelectorAll("[data-gym]").forEach(button => button.onclick = () => selected(routines.find(r => r.id === Number(button.dataset.gym))));
        };
        $("#gym-routine-search").oninput = render; render();
    }

    if (root.dataset.mode === "start") {
        let starting = false;
        let pendingStart;
        try { pendingStart = JSON.parse(sessionStorage.getItem("planner.workout.pendingStart")); } catch { }
        // Creation uses one retained token until acknowledgement, allowing retry after a lost
        // response without creating another workout.
        async function start(source) {
            if (starting) return;
            starting = true; dialogBusy = true; showError("");
            root.querySelectorAll("button").forEach(b => b.disabled = true);
            const body = pendingStart || { creationToken: crypto.randomUUID(), timeZoneId: Intl.DateTimeFormat().resolvedOptions().timeZone, ...source };
            pendingStart = body;
            // Retain the idempotency token if the connection fails during creation.
            try { sessionStorage.setItem("planner.workout.pendingStart", JSON.stringify(body)); } catch { }
            try {
                const result = await request("/Workouts/Start", body);
                try { sessionStorage.removeItem("planner.workout.pendingStart"); } catch { }
                const destination = new URL(workoutUrl(result.id), location.origin);
                if (result.templateCapped) destination.searchParams.set("capped", "true");
                location.href = destination.pathname + destination.search;
            } catch (error) {
                if (error.status >= 400 && error.status < 500) { pendingStart = null; try { sessionStorage.removeItem("planner.workout.pendingStart"); } catch { } }
                showError(error.message); starting = false; dialogBusy = false; root.querySelectorAll("button").forEach(b => b.disabled = false);
            }
        }
        root.querySelector('[data-start="empty"]').onclick = () => start({});
        root.querySelector('[data-start="routine"]').onclick = () => routinePicker(r => start({ sourceRoutineId: r.id }));
        root.querySelector('[data-start="previous"]').onclick = () => previousPicker(w => start({ sourceWorkoutId: w.id }));
        request("/Workouts/Search").then(result => {
            $("#recent-workouts").innerHTML = result.items.slice(0, 3).map(w => sessionCard(w)).join("") || '<p class="text-muted">Your workouts will appear here after you start your first session.</p>';
        }).catch(error => showError(error.message));
        if (pendingStart?.creationToken) {
            notice("Checking the workout that this tab was starting…");
            start({});
        }
        return;
    }

    if (root.dataset.mode === "history") {
        let sequence = 0;
        updateStartLink();
        const params = new URLSearchParams(location.search);
        $("#history-mode").value = params.get("mode") || (params.has("routineId") ? "routine" : params.getAll("exerciseIds").length > 1 ? "set" : params.has("exerciseIds") ? "exercise" : "all");
        if (!["all", "exercise", "set", "routine"].includes($("#history-mode").value)) $("#history-mode").value = "all";
        $("#history-exercise").value = params.get("exerciseIds") || ""; $("#history-routine").value = params.get("routineId") || "";
        root.querySelectorAll('#history-multiple input[type="checkbox"]').forEach(input => input.checked = params.getAll("exerciseIds").includes(input.value));
        function modeChanged() {
            const mode = $("#history-mode").value;
            $("#history-filter button[type=submit]").textContent = mode === "all" ? "View workouts" : "View progress";
            $("#history-single").hidden = mode !== "exercise"; $("#history-multiple").hidden = mode !== "set"; $("#history-routine-field").hidden = mode !== "routine";
            $("#history-routine-help").hidden = mode !== "routine";
            $("#history-exercise").required = mode === "exercise"; $("#history-routine").required = mode === "routine";
        }
        const exerciseChecks = [...root.querySelectorAll('.history-exercise-checks input')];
        const chips = $("#history-selected");
        function renderChips() {
            chips.replaceChildren();
            for (const check of exerciseChecks.filter(input => input.checked)) {
                const name = check.closest("label").textContent.trim();
                const remove = document.createElement("button");
                remove.type = "button";
                remove.className = "btn btn-outline-secondary exercise-chip";
                remove.textContent = `${name} ×`;
                remove.setAttribute("aria-label", `Remove ${name}`);
                remove.onclick = () => {
                    const index = [...chips.children].indexOf(remove);
                    check.checked = false;
                    check.dispatchEvent(new Event("change", { bubbles: true }));
                    (chips.children[index] || chips.lastElementChild || $("#history-exercise-search")).focus();
                };
                chips.append(remove);
            }
            $("#history-selected-label").hidden = !chips.childElementCount;
        }
        function clearResults(message) {
            $("#history-results").replaceChildren();
            $("#history-pages").replaceChildren();
            $(".history-legend").hidden = true;
            $("#history-table-help").hidden = true;
            $("#history-status").textContent = message;
        }
        // A filter edit invalidates both the displayed result and any request still in flight.
        $("#history-filter").addEventListener("change", event => {
            if (event.target.id === "history-exercise-search") return;
            sequence++;
            if (event.target.id === "history-mode") modeChanged();
            if (event.target.type === "checkbox") renderChips();
            showError("");
            const action = $("#history-filter button[type=submit]").textContent;
            clearResults(`Filters changed. Select ${action} to see results.`);
        });
        modeChanged();
        renderChips();
        $("#history-exercise-search").oninput = () => {
            const query = $("#history-exercise-search").value.toLowerCase();
            root.querySelectorAll(".history-exercise-checks label").forEach(label => label.hidden = !label.textContent.toLowerCase().includes(query));
        };
        function queryFor(page) {
            const mode = $("#history-mode").value, query = new URLSearchParams({ kind: "strength" }); query.set("mode", mode);
            if (mode === "routine") { if ($("#history-routine").value) query.set("routineId", $("#history-routine").value); }
            else if (mode === "exercise") { if ($("#history-exercise").value) query.append("exerciseIds", $("#history-exercise").value); }
            else if (mode === "set") root.querySelectorAll('#history-multiple input:checked').forEach(input => query.append("exerciseIds", input.value));
            if (page) query.set("page", page); return query;
        }
        async function load(page) {
            const query = queryFor(page);
            if (query.get("mode") !== "all" && !query.has("routineId") && !query.has("exerciseIds")) { showError("Choose at least one exercise or an existing gym routine."); return; }
            const mine = ++sequence;
            showError("");
            const mode = query.get("mode");
            const selectedNames = exerciseChecks.filter(check => check.checked).map(check => check.closest("label").textContent.trim());
            const context = mode === "all" ? "All strength workouts"
                : mode === "set" ? selectedNames.join(", ")
                : mode === "routine" ? `Current exercises in ${$("#history-routine").selectedOptions[0].textContent} (all workout sources)`
                : $("#history-exercise").selectedOptions[0].textContent;
            clearResults(`Loading results for ${context}.`);
            try {
                const all = query.get("mode") === "all";
                const result = await request(all ? `/Workouts/Search?page=${page || 1}` : `/Workouts/HistoryData?${query}`);
                if (mine !== sequence) return;
                query.set("page", result.pageNumber); history.replaceState(null, "", `/Workouts/Previous?${query}`); updateStartLink();
                const count = `${result.totalCount} workout${result.totalCount === 1 ? "" : "s"}`;
                const pageInfo = result.totalPages > 1 ? ` · Page ${result.pageNumber} of ${result.totalPages}` : "";
                $("#history-status").textContent = `${context} · ${count}${pageInfo}${result.totalCount ? " · Newest first" : ""}`;
                if (all) {
                    renderAll(result);
                } else {
                    $(".history-legend").hidden = !result.workouts.length;
                    $("#history-table-help").hidden = !result.workouts.length;
                    renderHistory(result);
                }
            } catch (error) {
                if (mine === sequence) {
                    clearResults(`Could not load results for ${context}.`);
                    showError(error.message);
                }
            }
        }
        // History columns are grouped by exercise and set; repeated exercise entries remain separate
        // reps/kg row pairs.
        function renderHistory(result) {
            if (!result.workouts.length) { $("#history-results").innerHTML = '<div class="schedule-empty">Log reps in a workout to start building your progress history.</div>'; $("#history-pages").replaceChildren(); return; }
            const widths = new Map(result.exercises.map(e => [e.id, Math.max(1, ...result.workouts.flatMap(w => w.items.filter(i => i.exerciseId === e.id).map(i => i.setCount)))]));
            let rows = "";
            for (const row of result.workouts) {
                const groups = new Map(result.exercises.map(e => [e.id, row.items.filter(i => i.exerciseId === e.id)]));
                const rounds = Math.max(1, ...[...groups.values()].map(entries => entries.length));
                for (let round = 0; round < rounds; round++) {
                    let reps = "", weights = "";
                    for (const exercise of result.exercises) {
                        const item = groups.get(exercise.id)[round], width = widths.get(exercise.id);
                        if (!item) { const blank = `<td colspan="${width}" class="history-blank exercise-boundary" aria-label="${escape(exercise.name)} not performed"></td>`; reps += blank; weights += blank; continue; }
                        reps += Array.from({ length: width }, (_, index) => `<td class="${index === 0 ? "exercise-boundary" : ""} ${index >= item.sets.length ? "history-blank" : ""}">${item.sets[index]?.reps ?? ""}</td>`).join("");
                        weights += item.allowDropsets ? Array.from({ length: width }, (_, index) => `<td class="${index === 0 ? "exercise-boundary" : ""} ${index >= item.sets.length ? "history-blank" : ""}">${item.sets[index]?.weight ?? ""}</td>`).join("") : `<td colspan="${width}" class="exercise-boundary" aria-label="${escape(exercise.name)} weight for all sets">${item.sets[0].weight}</td>`;
                    }
                    rows += `<tr class="history-reps"><th rowspan="2" scope="rowgroup" class="history-date"><a href="${escape(workoutUrl(row.workout.id))}">${localDate(row.workout.localDate)}</a><span>${escape(row.workout.title)}</span><small>${duration(row.workout.startedAtUtc, row.workout.finishedAtUtc, row.workout.isLocked)}${round ? ` · Entry ${round + 1}` : ""}</small></th><th scope="row" class="history-measure">Reps</th>${reps}</tr><tr class="history-weights"><th scope="row" class="history-measure">kg</th>${weights}</tr>`;
                }
            }
            $("#history-results").innerHTML = `<div class="workout-history-scroll" tabindex="0" role="region" aria-label="Workout progress table"><table class="workout-history-table"><caption class="visually-hidden">Logged reps and weights, newest workouts first. Blank exercise cells mean not performed.</caption><thead><tr><th rowspan="2" class="history-date">Date / workout</th><th rowspan="2" class="history-measure">Measure</th>${result.exercises.map(e => `<th colspan="${widths.get(e.id)}" scope="colgroup" class="exercise-boundary">${escape(e.name)}</th>`).join("")}</tr><tr>${result.exercises.map(e => Array.from({ length: widths.get(e.id) }, (_, i) => `<th scope="col">Set ${i + 1}</th>`).join("")).join("")}</tr></thead><tbody>${rows}</tbody></table></div>`;
            renderPages(result);
        }
        function renderAll(result) {
            $("#history-results").innerHTML = result.items.length ? `<div class="session-history-scroll" tabindex="0" role="region" aria-label="Strength sessions"><table class="table table-hover session-history-table"><caption class="visually-hidden">All workout logs, newest first</caption><thead><tr><th>Date</th><th>Workout</th><th>Started from</th><th>Duration</th><th>Status</th></tr></thead><tbody>${result.items.map(w => `<tr><td>${localDate(w.localDate)}</td><td><a href="${escape(workoutUrl(w.id))}">${escape(w.title)}</a></td><td>${escape(w.linkedRoutineName || "—")}</td><td>${duration(w.startedAtUtc, w.finishedAtUtc, w.isLocked)}</td><td>${w.isLocked ? "Read only" : w.isFinalized ? "Finished" : "In progress"}</td></tr>`).join("")}</tbody></table></div>` : '<div class="schedule-empty">No workouts yet. Log your first workout to see it here.</div>';
            renderPages(result);
        }
        function renderPages(result) { PlannerUi.pages($("#history-pages"), result.pageNumber, result.totalPages, load); }
        $("#history-filter").onsubmit = event => { event.preventDefault(); load(); };
        if ($("#history-mode").value === "all" || params.has("exerciseIds") || params.has("routineId")) {
            load(params.has("page") ? Number(params.get("page")) : undefined);
        } else {
            clearResults("Choose your filters and select View progress.");
        }
        return;
    }

    let workout = initial.workout, header = workout.header;
    let model = fromWorkout(workout), editing = false, blocked = header.isLocked, finishing = false, deleting = false;
    let savedTimes = { start: model.startedTime, finish: model.finishedTime, startUtc: header.startedAtUtc, finishUtc: header.finishedAtUtc };
    // Revision counters track local edits independently from SQL rowversion. Acknowledging an older
    // snapshot must not clear newer typing.
    let revision = 0, savedRevision = 0, inFlight = null, debounce, menu, menuTrigger;
    let serverOffset = Date.parse(header.serverNowUtc) - Date.now();
    const backupKey = `planner.workout.draft.${header.id}`;
    const restTimer = PlannerRest.mount($("#workout-rest-timer"), `planner.workout.rest.${header.id}`);
    if (header.isLocked) restTimer.stop();
    function fromWorkout(value) {
        return { title: value.header.title, linkedRoutineId: value.header.linkedRoutineId, linkedRoutineName: value.header.linkedRoutineName,
            startedTime: value.startedTime, finishedTime: value.finishedTime || "", items: value.items.map(i => ({ ...i, sets: i.sets.map(s => ({ reps: s.reps || "", weight: s.weight })) })) };
    }
    // Keep both the local model and the database version it was based on so recovery can detect
    // edits saved by another tab.
    function storeBackup() { try { sessionStorage.setItem(backupKey, JSON.stringify({ baseVersion: header.version, model })); } catch { } }
    function clearBackup() { try { sessionStorage.removeItem(backupKey); } catch { } }
    function status(text) { $("#workout-save-status").textContent = text; }
    // Reuse native constraints for autosave and immediate feedback. The live banner is fixed
    // in the viewport and the invalid input stays focused while the user corrects it.
    function validateFields() {
        const inputs = [...root.querySelectorAll("#workout-items input, #workout-started, #workout-finished")];
        let invalid;
        for (const input of inputs) {
            const valid = input.checkValidity();
            if (valid) {
                input.removeAttribute("aria-invalid");
                input.removeAttribute("aria-describedby");
            } else {
                input.setAttribute("aria-invalid", "true");
                input.setAttribute("aria-describedby", "workout-validation");
                invalid ||= input;
            }
        }
        const banner = $("#workout-validation");
        const message = !invalid ? "" : invalid.dataset.reps
            ? `${invalid.getAttribute("aria-label")} must be a whole number from ${invalid.min} to ${invalid.max}. These changes have not saved yet.`
            : `${invalid.getAttribute("aria-label") || invalid.labels?.[0]?.textContent.trim() || "Workout field"}: ${invalid.validationMessage} These changes have not saved yet.`;
        if (banner.textContent !== message) banner.textContent = message;
        banner.hidden = !invalid;
        return invalid;
    }
    function timeNow() { return new Intl.DateTimeFormat("en-GB", { timeZone: header.timeZoneId, hour: "2-digit", minute: "2-digit", hourCycle: "h23" }).format(new Date(Date.now() + serverOffset)); }
    function touch() {
        if (blocked || finishing) return;
        revision++; header.isFinalized = false; storeBackup(); status("Changes waiting to save…");
        $("#finish-workout").textContent = "Finish workout";
        validateFields();
        clearTimeout(debounce); debounce = setTimeout(() => flush(), 650);
    }
    // Read a validated full snapshot. Blank set inputs become null here and the service normalizes
    // them to zero for draft persistence.
    function payload(finalize) {
        const invalid = validateFields();
        if (invalid) { status("Check the highlighted fields. These changes have not saved yet."); if (finalize) invalid.focus(); return null; }
        if (!model.title.trim() || !model.startedTime) { showError("Enter a workout title and start time."); return null; }
        return { expectedVersion: header.version, title: model.title, linkedRoutineId: header.linkedRoutineId,
            startedTime: model.startedTime, finishedTime: model.finishedTime || null, finalize,
            items: model.items.map(item => ({ id: item.id, exerciseId: item.exerciseId, allowDropsets: item.allowDropsets, restSeconds: item.restSeconds || 0,
                sets: item.sets.map(set => ({ reps: set.reps === "" ? null : Number(set.reps), weight: set.weight === "" ? null : Number(set.weight) })) })) };
    }
    // Serialize saves. New input received during a request waits for its acknowledged rowversion,
    // then becomes a second snapshot.
    async function flush(finalize = false) {
        clearTimeout(debounce);
        if (blocked || deleting) return false;
        if (inFlight) { if (!await inFlight) return false; return flush(finalize); }
        if (!finalize && revision === savedRevision) return true;
        const body = payload(finalize); if (!body) return false;
        const sentRevision = revision; status("Saving…"); showError("");
        inFlight = (async () => {
            try {
                const result = await request(`/Workouts/Save/${header.id}`, body);
                // Advance only the acknowledged revision and version; keep active inputs intact
                // rather than redrawing them from this older response.
                header.version = result.version; savedRevision = sentRevision;
                savedTimes = { start: body.startedTime, finish: body.finishedTime || "", startUtc: result.startedAtUtc, finishUtc: result.finishedAtUtc };
                updateDuration();
                if (savedRevision === revision) { clearBackup(); status(finalize ? "Workout finished. All changes saved." : "All changes saved."); }
                else { storeBackup(); status("Saving your latest changes…"); }
                return true;
            } catch (error) {
                // Stop automatic writes on conflicts, locks or uncertain outcomes and retain a
                // recovery copy instead of silently overwriting server state.
                blocked = !error.status || error.status >= 500 || error.status === 401 || error.status === 409 || error.status === 423;
                if (error.status === 423) { header.isLocked = true; restTimer.stop(); }
                storeBackup(); showError(error.message); status("Changes not confirmed. Your entries have been kept in this tab.");
                syncControls(); return false;
            } finally { inFlight = null; }
        })();
        const success = await inFlight;
        if (!blocked && revision > sentRevision && !finalize) return flush();
        return success;
    }
    function syncControls() {
        if (blocked && !deleting) { closeMenu(); if (dialog.open) dialog.close(); }
        root.classList.toggle("is-editing", editing && !header.isLocked);
        $("#workout-mode").textContent = header.isLocked ? "Read only" : editing ? "Edit mode" : "Log mode";
        $("#workout-edit-toggle").hidden = header.isLocked;
        $("#workout-edit-toggle").disabled = blocked || finishing;
        $("#workout-edit-toggle").setAttribute("aria-label", editing ? "Done editing" : "Edit workout layout");
        $("#workout-edit-toggle").title = $("#workout-edit-toggle").getAttribute("aria-label");
        $("#workout-edit-toggle").setAttribute("aria-pressed", editing);
        root.querySelectorAll("#workout-items input, #workout-items select, #workout-items button, #workout-title input, #workout-started, #workout-finished, #finish-workout").forEach(control => control.disabled = blocked || finishing || deleting);
        $("#workout-menu").disabled = finishing || deleting;
        $("#workout-title").tabIndex = editing && !blocked ? 0 : -1;
        $("#workout-rename-title").hidden = !editing || blocked || header.isLocked;
        $("#workout-rename-title").disabled = finishing || deleting;
        $("#workout-lock-status").textContent = header.isLocked ? "Locked 24 hours after creation" : `Editable until ${new Date(header.locksAtUtc).toLocaleString("en-GB", { timeZone: header.timeZoneId, day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" })}`;
    }
    function renderHeading() {
        $("#workout-title").textContent = model.title;
        $("#workout-date").textContent = "Session date: " + localDate(header.localDate) + ". Time zone: " + header.timeZoneId.replaceAll("_", " ") + ".";
        $("#workout-source").textContent = header.linkedRoutineName || "Standalone workout";
        $("#workout-started").value = model.startedTime; $("#workout-finished").value = model.finishedTime;
        $("#finish-workout").textContent = header.isFinalized ? "Finish changes" : "Finish workout";
        updateDuration();
    }
    // Use acknowledged UTC instants when the clock fields match the saved values, keeping daylight-
    // saving duration consistent with the server.
    function updateDuration() {
        if (model.startedTime !== savedTimes.start || model.finishedTime !== savedTimes.finish) { $("#workout-duration").textContent = "Checking times…"; return; }
        if (header.isLocked && !savedTimes.finishUtc) { $("#workout-duration").textContent = "Finish not recorded"; return; }
        const end = savedTimes.finishUtc ? Date.parse(savedTimes.finishUtc) : Date.now() + serverOffset;
        const total = Math.max(0, Math.round((end - Date.parse(savedTimes.startUtc)) / 60000));
        $("#workout-duration").textContent = `${total} min${savedTimes.finishUtc ? "" : " so far"}`;
    }
    // Each card represents a stable exercise-entry GUID. Shared weights and dropsets change how the
    // set rows are displayed, not exercise identity.
    function renderItems() {
        $("#workout-items").innerHTML = model.items.map((item, index) => {
            const count = item.sets.length;
            return `<article class="workout-exercise" data-entry="${item.id}"><div class="workout-exercise-heading"><div><h2 class="h4">${escape(item.exerciseName)}</h2><div class="workout-edit-only"><label class="visually-hidden" for="exercise-${item.id}">Exercise ${index + 1}</label><select id="exercise-${item.id}" class="form-select workout-exercise-select" required></select></div></div><button type="button" class="icon-button workout-item-menu workout-edit-only" data-entry-menu="${item.id}" aria-label="Options for ${escape(item.exerciseName)}" aria-haspopup="menu" aria-expanded="false">&hellip;</button></div><div class="workout-exercise-controls"><label>Sets <select class="form-select form-select-sm" data-set-count="${item.id}" aria-label="Number of sets for ${escape(item.exerciseName)}">${[1, 2, 3, 4, 5].map(n => `<option ${n === count ? "selected" : ""}>${n}</option>`).join("")}</select></label><div class="workout-rest-fields"><label>Rest <input type="number" class="form-control form-control-sm" min="0" max="35791394" step="1" inputmode="numeric" data-rest-minutes="${item.id}" value="${Math.floor((item.restSeconds || 0) / 60)}" aria-label="Rest minutes for ${escape(item.exerciseName)}"></label><span>min</span><label class="visually-hidden" for="rest-seconds-${item.id}">Rest seconds for ${escape(item.exerciseName)}</label><input id="rest-seconds-${item.id}" type="number" class="form-control form-control-sm" min="0" max="59" step="1" inputmode="numeric" data-rest-seconds="${item.id}" value="${(item.restSeconds || 0) % 60}"><span>sec</span></div><label class="form-check workout-edit-only"><input class="form-check-input" type="checkbox" data-dropsets="${item.id}" ${item.allowDropsets ? "checked" : ""}><span class="form-check-label">Per-set weights (allow dropsets)</span></label></div><table class="workout-set-table"><caption class="visually-hidden">Sets, reps and weight for ${escape(item.exerciseName)}</caption><thead><tr><th scope="row">Set</th>${item.sets.map((_, n) => `<th scope="col">${n + 1}</th>`).join("")}</tr></thead><tbody><tr><th scope="row">Reps</th>${item.sets.map((set, n) => `<td><input type="number" min="0" max="100" step="1" inputmode="numeric" data-reps="${item.id}" data-set="${n}" value="${escape(set.reps)}" placeholder="0" aria-label="${escape(item.exerciseName)}, set ${n + 1} reps"></td>`).join("")}</tr><tr class="workout-weight-row"><th scope="row">kg</th>${item.allowDropsets ? item.sets.map((set, n) => `<td><input type="number" min="0" max="999999.99" step="0.01" inputmode="decimal" data-weight="${item.id}" data-set="${n}" value="${escape(set.weight)}" placeholder="0" aria-label="${escape(item.exerciseName)}, set ${n + 1} weight in kg"></td>`).join("") : `<td colspan="${count}"><input type="number" min="0" max="999999.99" step="0.01" inputmode="decimal" data-shared-weight="${item.id}" value="${escape(item.sets[0].weight)}" placeholder="0" aria-label="${escape(item.exerciseName)}, weight in kg for all sets"></td>`}</tr></tbody></table></article>`;
        }).join("");
        for (const item of model.items) {
            const heading = root.querySelector(`[data-entry="${item.id}"] .workout-exercise-heading`);
            const remove = document.createElement("button");
            remove.type = "button"; remove.className = "btn btn-sm btn-outline-danger workout-edit-only";
            remove.textContent = "Remove exercise"; remove.dataset.removeExercise = item.id;
            remove.setAttribute("aria-label", "Remove " + item.exerciseName + " from this workout");
            heading.append(remove);
            const dropsets=root.querySelector(`[data-entry="${item.id}"] [data-dropsets]`)?.closest("label");
            if(dropsets){const help=document.createElement("button");help.type="button";help.dataset.plannerHelp="dropsets";help.setAttribute("aria-label","Explain per-set weights");dropsets.after(help);help.classList.add("workout-edit-only");}
        }
        if (!model.items.length) {
            $("#workout-items").innerHTML = header.isLocked
                ? '<div class="schedule-empty"><h2 class="h4">No exercises were logged.</h2><p>Only exercises with completed reps are kept.</p></div>'
                : `<div class="schedule-empty workout-empty-state">
                    <h2 class="h4">Ready for your first exercise.</h2>
                    <button type="button" id="workout-edit-empty" class="btn btn-primary">Edit workout layout</button>
                </div>`;
        }
        if (!header.isLocked) {
            $("#workout-items").insertAdjacentHTML("beforeend",
                '<button type="button" id="workout-add-bottom" class="editor-add-card workout-edit-only" data-workout-add>+ Add exercise</button>');
        }
        for (const item of model.items) {
            const select = $(`#exercise-${item.id}`);
            PlannerExerciseCatalogue.wire(select, item.exerciseId, exercise => {
                if (blocked || finishing) return;
                item.exerciseId = exercise.id; item.exerciseName = exercise.name; touch(); renderItems();
            }).then(() => { if (blocked || finishing) select.disabled = true; }).catch(error => showError(error.message));
        }
        if ($("#workout-edit-empty")) $("#workout-edit-empty").onclick = () => {
            if (blocked || finishing) return;
            editing = true;
            syncControls();
            $("#workout-add-bottom").focus();
        };
        syncControls();
        validateFields();
    }
    $("#workout-items").addEventListener("input", event => {
        if (blocked || finishing) return;
        const input = event.target, restId = input.dataset.restMinutes || input.dataset.restSeconds;
        if (restId) {
            const item = model.items.find(i => i.id === restId), minutes = root.querySelector(`[data-rest-minutes="${restId}"]`), seconds = root.querySelector(`[data-rest-seconds="${restId}"]`);
            minutes.setCustomValidity(""); seconds.setCustomValidity("");
            const value = Number(minutes.value) * 60 + Number(seconds.value);
            if (!minutes.value || !seconds.value || !minutes.checkValidity() || !seconds.checkValidity() || value > 2147483647) {
                minutes.setCustomValidity("Enter a valid rest duration in minutes and seconds."); status("Check the rest duration. These changes have not saved yet."); validateFields(); return;
            }
            item.restSeconds = value; touch(); return;
        }
        const id = input.dataset.reps || input.dataset.weight || input.dataset.sharedWeight;
        if (!id) return;
        const item = model.items.find(i => i.id === id);
        if (input.dataset.reps) { item.sets[Number(input.dataset.set)].reps = input.value; input.dataset.repsChanged = "true"; }
        else if (input.dataset.weight) item.sets[Number(input.dataset.set)].weight = input.value;
        else item.sets.forEach(set => set.weight = input.value);
        touch();
    });
    function commitReps(control) {
        if (blocked || finishing || !control.dataset.reps || control.dataset.repsChanged !== "true") return;
        delete control.dataset.repsChanged;
        if (!control.checkValidity() || Number(control.value) <= 0) return;
        const item = model.items.find(i => i.id === control.dataset.reps);
        restTimer.start(item.restSeconds || 0, `${item.exerciseName} · Set ${Number(control.dataset.set) + 1}`);
    }
    $("#workout-items").addEventListener("focusout", event => commitReps(event.target));
    $("#workout-items").addEventListener("change", event => {
        if (blocked || finishing) return;
        const control = event.target;
        commitReps(control);
        if (control.dataset.setCount) {
            const item = model.items.find(i => i.id === control.dataset.setCount), count = Number(control.value);
            item.sets = Array.from({ length: count }, (_, n) => item.sets[n] || { reps: "", weight: item.sets[0].weight });
            touch(); renderItems();
        }
        if (control.dataset.dropsets) {
            const item = model.items.find(i => i.id === control.dataset.dropsets), enabled = control.checked;
            const apply = () => { item.allowDropsets = enabled; if (!enabled) item.sets.forEach(set => set.weight = item.sets[0].weight); touch(); renderItems(); };
            if (!enabled && new Set(item.sets.map(s => Number(s.weight))).size > 1) {
                control.checked = true;
                showDialog("Use one weight for this exercise?", `<p>The weight from set 1 (${escape(item.sets[0].weight)} kg) will apply to every set of ${escape(item.exerciseName)}.</p>`, cancel + '<button class="btn btn-primary" type="submit">Use one weight</button>', () => { apply(); dialog.close(); });
            } else apply();
        }
    });
    $("#workout-items").addEventListener("keydown", event => {
        if (event.key === "Enter" && event.target.dataset.reps) { event.preventDefault(); commitReps(event.target); event.target.blur(); }
    });
    for (const [id, property] of [["#workout-started", "startedTime"], ["#workout-finished", "finishedTime"]]) {
        $(id).oninput = event => { if (!blocked && !finishing) { model[property] = event.target.value; updateDuration(); touch(); } };
    }
    // Flush current edits before finalizing; finalization trims unused sets server-side but does not
    // shorten the 24-hour correction window.
    async function finishWorkout() {
        if (blocked || finishing) return;
        if (!commitTitle()) return;
        if (!model.finishedTime) { model.finishedTime = timeNow(); $("#workout-finished").value = model.finishedTime; touch(); }
        if (!payload(true)) return;
        finishing = true; syncControls(); closeMenu();
        try {
            if (!await flush(true)) return;
            workout = await request(`/Workouts/Data/${header.id}`); header = workout.header; model = fromWorkout(workout);
            serverOffset = Date.parse(header.serverNowUtc) - Date.now(); revision = savedRevision = 0; clearBackup(); editing = false;
            restTimer.stop(); renderHeading(); renderItems(); status("Workout finished. All changes saved.");
        } catch (error) { blocked = true; showError("Your workout was saved, but the updated log could not be loaded. Reload this page."); }
        finally { finishing = false; syncControls(); }
    }
    $("#finish-workout").onclick = finishWorkout;
    $("#workout-edit-toggle").onclick = async () => { if (blocked || finishing || !commitTitle()) return; if (editing && !await flush()) return; editing = !editing; closeMenu(); syncControls(); };
    function commitTitle() {
        const input = $("#workout-title input");
        if (!input) return true;
        if (!input.value.trim()) { showError("Enter a workout title."); input.focus(); return false; }
        model.title = input.value.trim(); $("#workout-title").textContent = model.title; touch(); return true;
    }
    function rename() {
        if (!editing || blocked || finishing) return;
        const existing = $("#workout-title input");
        if (existing) { existing.focus(); return; }
        const title = $("#workout-title"), previous = model.title, input = document.createElement("input");
        input.className = "form-control workout-title-input"; input.maxLength = 150; input.value = previous; input.setAttribute("aria-label", "Workout title"); title.replaceChildren(input); input.focus(); input.select();
        input.onkeydown = event => {
            if (event.key === "Escape") { title.textContent = previous; title.focus(); }
            if (event.key === "Enter") { event.preventDefault(); if (commitTitle()) title.focus(); }
        };
    }
    $("#workout-rename-title").onclick = rename;
    $("#workout-title").onclick = event => { if (event.target === event.currentTarget) rename(); };
    $("#workout-title").onkeydown = event => {
        if (event.target === event.currentTarget && ["Enter", "F2"].includes(event.key)) { event.preventDefault(); rename(); }
    };
    function addExercise(position) {
        if (blocked || finishing) return;
        let selected;
        showDialog("Add an exercise", '<label for="add-workout-exercise" class="form-label">Exercise</label><select id="add-workout-exercise" class="form-select" required></select>', cancel + '<button type="submit" class="btn btn-primary">Add exercise</button>', () => {
            if (!selected) return;
            if (model.items.length >= 100) { showError("A workout can contain up to 100 exercise entries."); return; }
            model.items.splice(position, 0, { id: crypto.randomUUID(), exerciseId: selected.id, exerciseName: selected.name, allowDropsets: false, sets: [{ reps: "", weight: 0 }] });
            touch(); renderItems(); dialog.close();
            $("#workout-add-bottom").focus();
        });
        PlannerExerciseCatalogue.wire($("#add-workout-exercise"), null, exercise => { selected = exercise; }).catch(error => showError(error.message));
    }
    // Deletion is allowed after the edit window, but uses the latest acknowledged version and waits
    // for any active autosave.
    function deleteWorkout() {
        showDialog("Delete this workout?", `<p>Permanently delete <strong>${escape(header.title)}</strong> from ${localDate(header.localDate)}, including all its logged sets?</p><p>Your exercises, other workouts and the linked routine will be kept. This cannot be undone.</p>`, cancel + '<button type="submit" class="btn btn-danger">Delete workout</button>', async () => {
            dialogBusy = deleting = true; clearTimeout(debounce); syncControls();
            dialog.querySelectorAll("button").forEach(b => b.disabled = true);
            try {
                // Wait for any acknowledged autosave before using its latest version.
                if (inFlight && !await inFlight) throw new Error("The last save could not be confirmed. Reload this workout before deleting it.");
                if (blocked && !header.isLocked) throw new Error("Reload this workout before deleting it so you can review the saved version.");
                await request(`/Workouts/Delete/${header.id}`, { expectedVersion: header.version });
                clearBackup(); savedRevision = revision; $("#workout-title").textContent = model.title;
                location.href = "/Workouts/Previous?mode=all";
            } catch (error) {
                showError(error.message); dialogBusy = deleting = false;
                dialog.querySelectorAll("button").forEach(b => b.disabled = false);
                $("#workout-menu").disabled = false;
                if (!blocked) { syncControls(); if (revision !== savedRevision) debounce = setTimeout(() => flush(), 650); }
            }
        });
    }
    function closeMenu() { menu?.remove(); menu = null; menuTrigger?.setAttribute("aria-expanded", "false"); menuTrigger = null; }
    function openMenu(trigger, item) {
        if (finishing || deleting || item && (!editing || blocked)) return;
        if (menuTrigger === trigger) { closeMenu(); return; }
        closeMenu(); menuTrigger = trigger; trigger.setAttribute("aria-expanded", "true");
        menu = document.createElement("div"); menu.className = "planner-menu"; menu.setAttribute("role", "menu"); document.body.append(menu);
        function button(text, action, danger = false) { const b = document.createElement("button"); b.type = "button"; b.setAttribute("role", "menuitem"); b.textContent = text; if (danger) b.className = "menu-danger"; b.onclick = () => { closeMenu(); action(); }; menu.append(b); return b; }
        if (!item) {
            const renameButton = button(header.isLocked ? "Rename unavailable (read only)" : "Rename Workout", () => {
                if (editing) { rename(); return; }
                PlannerEntries.rename("workout",model.title,async name => {
                    if (blocked || finishing || header.isLocked) return false;
                    if (!await flush()) { if(blocked)throw Error("Reload to review unconfirmed changes before retrying this name."); return false; }
                    const previous = model.title; model.title = name; touch(); clearTimeout(debounce);
                    const saved = await flush();
                    if (saved) renderHeading(); else { model.title = previous; if(blocked)throw Error("Reload to review the saved workout before retrying this name."); }
                    return saved;
                });
            });
            renameButton.disabled = header.isLocked || blocked || finishing;
            button("Delete Workout", deleteWorkout, true);
        }
        else {
            const position = model.items.indexOf(item);
            button("Add Exercise Above", () => addExercise(position)); button("Add Exercise Below", () => addExercise(position + 1));
            button("Change Exercise", () => $(`#exercise-${item.id}`).focus());
            for (const direction of [-1, 1]) if (position + direction >= 0 && position + direction < model.items.length) button(`Move Exercise ${direction < 0 ? "Up" : "Down"}`, () => {
                model.items.splice(position, 1); model.items.splice(position + direction, 0, item); touch(); renderItems();
            });
            button("Remove Exercise", () => removeExercise(item), true);
        }
        const bounds = trigger.getBoundingClientRect(), size = menu.getBoundingClientRect();
        menu.style.left = `${Math.max(8, Math.min(bounds.right - size.width, innerWidth - size.width - 8))}px`;
        menu.style.top = `${Math.max(8, bounds.bottom + size.height > innerHeight - 8 ? bounds.top - size.height : bounds.bottom + 4)}px`;
        menu.firstElementChild.focus({ preventScroll: true });
        menu.onkeydown = event => {
            if (event.key === "Escape") { const previous = menuTrigger; closeMenu(); previous?.focus(); return; }
            const buttons = [...menu.children], index = buttons.indexOf(document.activeElement);
            if (event.key === "ArrowDown" || event.key === "ArrowUp") { event.preventDefault(); buttons[(index + (event.key === "ArrowDown" ? 1 : buttons.length - 1)) % buttons.length].focus(); }
        };
    }
    $("#workout-menu").onclick = event => openMenu(event.currentTarget);
    function removeExercise(item) {
        if (!item || !editing || blocked || finishing || deleting || header.isLocked) return;
        showDialog("Remove this exercise?", `<p>Remove ${escape(item.exerciseName)} and its logged sets from this workout? Your routine, exercise catalogue and other workouts are kept.</p>`, cancel + '<button type="submit" class="btn btn-danger">Remove exercise</button>', () => {
            if (blocked || finishing || deleting || header.isLocked || !editing) return;
            const index = model.items.indexOf(item); if (index < 0) return;
            model.items.splice(index, 1); restTimer.stop(); touch(); renderItems(); dialog.close();
            root.querySelector("#workout-add-bottom")?.focus();
        });
    }
    $("#workout-items").addEventListener("click", event => {
        const remove = event.target.closest("[data-remove-exercise]");
        if (remove) { removeExercise(model.items.find(i => i.id === remove.dataset.removeExercise)); return; }
        if (event.target.closest("[data-workout-add]") && editing) addExercise(model.items.length);
        const button = event.target.closest("[data-entry-menu]");
        if (button) openMenu(button, model.items.find(i => i.id === button.dataset.entryMenu));
    });
    document.addEventListener("click", event => { if (!event.target.closest(".planner-menu, [data-entry-menu], #workout-menu")) closeMenu(); });
    window.addEventListener("resize", closeMenu);
    window.addEventListener("scroll", event => { if (!event.target.closest?.(".planner-menu")) closeMenu(); }, true);
    document.addEventListener("click", async event => {
        const link = event.target.closest("a[href]");
        if (!link || event.defaultPrevented || event.ctrlKey || event.metaKey || link.target === "_blank" || link.closest("#workout-error") || blocked || revision === savedRevision && !inFlight && !$("#workout-title input")) return;
        event.preventDefault(); if (commitTitle() && await flush()) location.href = link.href;
    });
    window.addEventListener("beforeunload", event => { if (revision !== savedRevision || inFlight || $("#workout-title input")) { event.preventDefault(); event.returnValue = ""; } });
    // Same-version input can resume automatically. A different database version requires review, and
    // a locked log permits inspection only.
    function recoverDraft() {
        let backup; try { backup = JSON.parse(sessionStorage.getItem(backupKey)); } catch { }
        if (!backup?.model || !Array.isArray(backup.model.items) || typeof backup.model.title !== "string") return;
        if (backup.baseVersion === header.version && !header.isLocked) { model = backup.model; revision = 1; notice("Your unsaved entries from this tab have been restored and will be saved automatically."); debounce = setTimeout(() => flush(), 650); return; }
        notice("This tab has an unconfirmed draft from an older page version. Your saved workout is shown below.");
        const review = document.createElement("button"); review.type = "button"; review.className = "btn btn-sm btn-outline-secondary ms-2"; review.textContent = "Review recovered entries"; $("#workout-notice").append(review);
        review.onclick = () => showDialog("Recovered entries", `<p>These entries were not confirmed as saved. Compare them with the saved log before replacing it.</p><h3 class="h5">${escape(backup.model.title)}</h3>${backup.model.items.map(i => `<p><strong>${escape(i.exerciseName)}</strong><br>Reps: ${i.sets.map(s => escape(s.reps || 0)).join(", ")}<br>kg: ${i.sets.map(s => escape(s.weight || 0)).join(", ")}</p>`).join("")}`, cancel + (header.isLocked ? "" : '<button class="btn btn-primary" type="submit">Use these entries</button>'), () => { model = backup.model; blocked = false; touch(); renderHeading(); renderItems(); notice(""); dialog.close(); });
    }
    recoverDraft(); renderHeading(); renderItems();
    if (new URLSearchParams(location.search).has("capped")) notice("The source routine planned more than five sets for an exercise. The workout starts with five sets for that entry; the routine itself is unchanged.");
    if (!header.isLocked) setTimeout(async () => {
        blocked = true; header.isLocked = true; restTimer.stop(); editing = false; closeMenu(); syncControls();
        if (revision !== savedRevision || inFlight) { storeBackup(); showError("The 24-hour editing window has ended. The last changes could not be confirmed; your entries are kept in this tab."); }
        else { notice("This workout is now read-only because it is 24 hours old."); try { const latest = await request(`/Workouts/Data/${header.id}`); workout = latest; header = latest.header; model = fromWorkout(latest); renderHeading(); renderItems(); } catch { } }
    }, Math.max(0, Date.parse(header.locksAtUtc) - Date.parse(header.serverNowUtc)));
    setInterval(updateDuration, 30000);
})();

