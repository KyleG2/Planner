// Read-only date and to-do selections for the print workspace.
(() => {
    "use strict";
    const $ = selector => document.querySelector(selector);
    const data = JSON.parse($("#batch-data").textContent);
    const list = $("#batch-selection"), prepare = $("#batch-prepare");
    const model = PlannerPrintModel;
    const node = (tag, text) => {
        const element = document.createElement(tag);
        if (text != null) element.textContent = text;
        return element;
    };
    if (data.kind === "day") {
        const start = $("#batch-start");
        const weekday = new Intl.DateTimeFormat("en-GB", {
            timeZone:"UTC", weekday:"long", day:"numeric", month:"long", year:"numeric"
        });
        function dates() {
            list.replaceChildren();
            if (!start.value || !start.validity.valid) return;
            const day = new Date(start.value + "T12:00:00Z");
            for (let i = 0; i < 7; i++) {
                list.append(node("li", weekday.format(day)));
                day.setUTCDate(day.getUTCDate() + 1);
            }
        }
        start.addEventListener("input", dates);
        $("#batch-form").addEventListener("formdata", event => {
            for(const key of ["completed","timed","whenever","hidePaths"])
                event.formData.set(key, String($("#batch-"+key).checked));
        });
        dates();
        return;
    }

    const snapshot = JSON.parse($("#print-data").textContent).snapshot;
    const prepared = Array.isArray(snapshot) ? snapshot : [snapshot];
    function savedItem(view) {
        const occurrence = view.isTemplate ? "" : view.occurrenceDate || "";
        return {
            key: view.entry.id + "|" + occurrence + "|" + !!view.isTemplate,
            title: view.entry.title,
            type: view.entry.type,
            context: model.todo(view, true).context,
            ok: true
        };
    }
    const selected = prepared.map(savedItem);
    const previewKeys = selected.map(item => item.key);
    const error = text => { $("#batch-error").textContent = text; $("#batch-error").hidden = !text; };
    const dateEnabled = type => type === "R" || type === "T";
    const button = (text, action, description) => {
        const control = node("button", text);
        control.className = "btn btn-sm btn-outline-secondary";
        control.type = "button";
        if (description) control.setAttribute("aria-label", description);
        control.onclick = action;
        return control;
    };
    function dateField(title, value) {
        const input = node("input");
        input.className = "form-control form-control-sm";
        input.type = "date";
        input.min = "1900-01-01";
        input.value = value;
        input.setAttribute("aria-label", "Occurrence date for " + title);
        return input;
    }
    function templateField(checked) {
        const label = node("label"), input = node("input");
        label.className = "print-check-option";
        input.type = "checkbox";
        input.className = "form-check-input";
        input.checked = checked;
        label.append(input, " Blank template");
        return { label, input };
    }
    function occurrenceFields(type, fields) {
        const details = node("details");
        details.className = "print-occurrence-fields";
        details.append(node("summary", type === "R" ? "Date or template" : "Occurrence date"), fields);
        return details;
    }
    async function read(url) {
        const response = await fetch(url, { cache:"no-store", headers:{ Accept:"application/json" } });
        if (response.redirected || response.headers.get("content-type")?.includes("text/html"))
            throw Error("Sign in again, then return to this selection.");
        const result = await response.json();
        if (!response.ok) throw Error(result.detail || "The selection is unavailable.");
        return result;
    }
    function updateActions() {
        const unique = new Set(selected.map(item => item.key)).size === selected.length;
        const valid = selected.length > 0 && unique && selected.every(item => item.ok && !item.pending);
        const matchesPreview = valid && previewKeys.length === selected.length &&
            selected.every((item, index) => previewKeys[index] === item.key);
        prepare.disabled = !valid || matchesPreview;
        $("#batch-count").textContent = selected.length + " selected";
        $("#batch-empty").hidden = selected.length > 0;
        document.dispatchEvent(new CustomEvent("planner:print-selection", { detail:{ matchesPreview } }));
        error(unique ? "" : "The same occurrence or template is selected twice.");
    }
    function move(index, direction) {
        const target = index + direction;
        [selected[index], selected[target]] = [selected[target], selected[index]];
        render();
        const row = list.children[target];
        (row.querySelector(`[data-move="${direction}"]:not(:disabled)`) || row.querySelector("[data-move]:not(:disabled)"))?.focus();
    }
    function render() {
        const top = list.scrollTop;
        list.replaceChildren();
        selected.forEach((item, index) => {
            const li = node("li"), name = item.title || "Selected item";
            li.append(node("strong", name));
            if (item.context) li.append(node("p", item.context));
            const pendingMessage = "Apply the new date or template with Update selection.";
            const status = node("p", item.pending ? pendingMessage : item.status || "");
            status.className = "print-pick-status";
            status.hidden = !status.textContent;
            status.setAttribute("role", "status");
            li.append(status);
            const [id, savedDate, savedTemplate] = item.key.split("|");
            if (dateEnabled(item.type)) {
                const fields = node("div");
                fields.className = "print-picker-fields";
                const date = dateField(name, item.pending?.date ?? savedDate);
                const template = templateField(item.pending?.template ?? savedTemplate === "true");
                const apply = button("Update selection", () => {
                    if (!date.disabled && !date.reportValidity()) return;
                    item.key = id + "|" + (template.input.checked ? "" : date.value) + "|" + template.input.checked;
                    item.pending = null;
                    void resolve(item);
                });
                apply.hidden = !item.pending;
                date.disabled = template.input.checked;
                fields.append(date);
                if (item.type === "R") fields.append(template.label);
                fields.append(apply);
                function edit() {
                    date.disabled = template.input.checked;
                    const changed = template.input.checked !== (savedTemplate === "true") || (!date.disabled && date.value !== savedDate);
                    item.pending = changed ? { date:date.value, template:template.input.checked } : null;
                    apply.hidden = !changed;
                    status.textContent = changed ? pendingMessage : item.status || "";
                    status.hidden = !status.textContent;
                    updateActions();
                }
                date.addEventListener("input", edit);
                template.input.addEventListener("change", edit);
                const details = occurrenceFields(item.type, fields);
                details.open = !!item.pending;
                li.append(details);
            }
            const actions = node("div");
            actions.className = "print-picker-actions";
            const up = button("↑", () => move(index, -1), "Move up " + name);
            const down = button("↓", () => move(index, 1), "Move down " + name);
            up.disabled = index === 0;
            down.disabled = index === selected.length - 1;
            up.dataset.move = "-1";
            down.dataset.move = "1";
            actions.append(up, down, button("Remove", () => {
                selected.splice(index, 1);
                render();
                const next = list.children[Math.min(index, list.children.length - 1)];
                (next?.querySelector(".print-picker-actions button:last-child") || $("#batch-search")).focus();
            }, "Remove " + name));
            const hidden = node("input");
            hidden.type = "hidden";
            hidden.name = "pick";
            hidden.value = item.key;
            li.append(actions, hidden);
            list.append(li);
        });
        list.scrollTop = top;
        updateActions();
    }
    async function resolve(item) {
        item.ok = false;
        item.status = "Loading saved content.";
        render();
        const key = item.key;
        try {
            const [id, date, template] = key.split("|");
            if (!/^[1-9]\d*$/.test(id) || !["true","false"].includes(template))
                throw Error("Invalid selection. Remove it and choose the list again.");
            const view = await read("/Entries/Data/" + id + "?" + new URLSearchParams({ date, template }));
            if (item.key !== key || !selected.includes(item)) return;
            if (!["S","T","O","R","P"].includes(view.entry.type)) throw Error("Only to-dos and lists can be printed as cards.");
            const saved = savedItem(view);
            Object.assign(item, saved, view.isArchived
                ? { ok:false, status:"Historical checkmarks are unavailable. Remove this item or choose its blank template." }
                : { status:"" });
        } catch (failure) {
            if (!selected.includes(item) || item.key !== key) return;
            item.status = failure.message;
        }
        render();
    }
    function add(key, title) {
        if (selected.length >= 50) { error("Choose up to 50 selections per print job."); return; }
        if (selected.some(item => item.key === key)) { error("That occurrence or template is already selected."); return; }
        const item = { key, title, ok:false };
        selected.push(item);
        void resolve(item);
    }
    let sequence = 0;
    const names = { S:"Single to-do", T:"Single to-do", O:"To-do list", R:"To-do list", P:"Permanent list" };
    async function search(page = 1) {
        const mine = ++sequence, status = $("#batch-search-status"), results = $("#batch-results"), pages = $("#batch-pages");
        status.textContent = "Searching…";
        try {
            const result = await read("/Entries/Search?" + new URLSearchParams({ scope:"todos", active:"false", sort:"name", name:$("#batch-search").value, page }));
            if (mine !== sequence) return;
            results.replaceChildren();
            pages.replaceChildren();
            status.textContent = result.totalCount ? result.totalCount + " saved to-dos and lists" : "No saved items match.";
            for (const entry of result.items) {
                const row = node("div"), description = node("div"), fields = node("div");
                row.className = "print-picker-result";
                description.append(node("strong", entry.title), node("p", [names[entry.type], model.date(entry.date)].filter(Boolean).join(" · ")));
                fields.className = "print-picker-fields";
                const date = dateField(entry.title, entry.type === "P" ? "" : entry.date || "");
                const template = templateField(false);
                template.input.onchange = () => { date.disabled = template.input.checked; };
                if (dateEnabled(entry.type)) fields.append(date);
                if (entry.type === "R") fields.append(template.label);
                row.append(description, button("Add", () => {
                    if (!dateEnabled(entry.type) || date.disabled || date.reportValidity())
                        add(entry.id + "|" + (template.input.checked ? "" : date.value) + "|" + template.input.checked, entry.title);
                }, "Add " + entry.title + " to selection"));
                if (dateEnabled(entry.type)) row.append(occurrenceFields(entry.type, fields));
                results.append(row);
            }
            if (result.pageNumber > 1) pages.append(button("Previous results", () => search(result.pageNumber-1)));
            if (result.pageNumber < result.totalPages) pages.append(button("Next results", () => search(result.pageNumber+1)));
        } catch (failure) { if (mine === sequence) status.textContent = failure.message; }
    }
    const cancelSearch=PlannerUi.liveSearch($("#batch-search"),()=>search(),()=>sequence++);
    $("#batch-find").onclick = () => {cancelSearch();search();};
    $("#batch-search").onkeydown = event => { if (event.key === "Enter") { event.preventDefault(); cancelSearch(); search(); } };
    $("#batch-form").onsubmit = event => { if (prepare.disabled) event.preventDefault(); };
    if (!prepared.length) for (const key of data.picks) add(key);
    render();
    search();
})();
