// Planner App/wwwroot/js/plan-timing.js
// Shared PlannerTiming dialog and pointer-reordering helper used by daily plans, routines and to-
// dos. MVC Plans endpoints return expanded trees, concurrency versions and conflict previews; day-
// plan.css styles the tree.

window.PlannerTiming = (() => {
    "use strict";
    const esc = value => String(value ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
    // Minute offsets are measured from the source occurrence's midnight: divide by 1440 for the day
    // number and use the remainder for the clock.
    const format = minute => minute == null ? "No time" : `Day ${Math.floor(minute / 1440) + 1} · ${String(Math.floor(minute % 1440 / 60)).padStart(2, "0")}:${String(minute % 60).padStart(2, "0")}`;
    const all = node => [node, ...node.children.flatMap(all)];
    let dialog, view, busy = false, blocked = false, changed = false, silentMove = false, timeDrafts = [];
    const recoveryKey = () => "planner.timing." + view.kind + "." + view.id;
    function requestTimingClose() {
        if (busy) return;
        if (!timeDrafts.some(read => read())) { dialog.close(); return; }
        const prompt = PlannerEntries.confirm("Discard unsaved time changes?", "Keep editing to save these times, or discard their unsaved values.",
            () => { PlannerEntries.close(); sessionStorage.removeItem(recoveryKey()); dialog.close(); }, "Discard changes",true,
            {local:true,onCancel:() => PlannerEntries.close()});
        prompt.querySelector("[data-entry-close]").textContent = "Keep editing";
    }
    window.addEventListener("beforeunload",event => {
        if (busy || dialog?.open && timeDrafts.some(read => read())) {event.preventDefault();event.returnValue="";}
    });
    // The shared daily-plan/timing HTTP helper adds antiforgery to writes and distinguishes API
    // status from an unconfirmed connection.
    async function request(url, body) {
        const response = await fetch(url, body === undefined ? {} : { method: "POST", headers: { "Content-Type": "application/json", RequestVerificationToken: document.querySelector('input[name="__RequestVerificationToken"]').value }, body: JSON.stringify(body) });
        let result; try { result = await response.json(); } catch { }
        if (!response.ok || result === undefined) { const error = Error(result?.detail || "The connection was interrupted. Reload to check what was saved before trying again."); error.status = response.status; throw error; } return result;
    }
    // Pointer events support touch as well as a mouse. Only the handle starts a
    // drag, so scrolling, editing and the stationary arrow buttons remain usable.
    function drag(holder, rows, moved) {
        let active, line;
        holder.addEventListener("pointerdown", event => {
            const handle = event.target.closest("[data-drag]"); if (!handle || event.button !== 0 || handle.disabled) return;
            const row = handle.closest("[data-sort-key]"); if (!rows().includes(row)) return;
            event.preventDefault(); handle.setPointerCapture(event.pointerId);
            active = { row, handle, y: event.clientY, index: rows().indexOf(row) };
            line = document.createElement("div"); line.className = "plan-drop-line"; line.setAttribute("aria-hidden", "true"); document.body.append(line);
            row.classList.add("plan-dragging");
        });
        holder.addEventListener("pointermove", event => {
            if (!active) return;
            const siblings = rows(), target = siblings.find(row => { const rect = row.getBoundingClientRect(); return event.clientY < rect.top + rect.height / 2; });
            const insertion = target ? siblings.indexOf(target) : siblings.length;
            active.index = insertion > siblings.indexOf(active.row) ? insertion - 1 : insertion;
            const rect = (target || siblings.at(-1)).getBoundingClientRect();
            Object.assign(line.style, { left: rect.left + "px", width: rect.width + "px", top: (target ? rect.top : rect.bottom) + "px" });
            active.row.style.setProperty("--drag-y", `${Math.max(-24, Math.min(24, event.clientY - active.y))}px`);
            if (event.clientY < 90) holder.scrollBy(0, -12); else if (event.clientY > innerHeight - 90) holder.scrollBy(0, 12);
        });
        const finish = event => {
            if (!active) return;
            const previous = active; active = null; line?.remove(); previous.row.classList.remove("plan-dragging"); previous.row.style.removeProperty("--drag-y");
            if (event.type !== "pointercancel" && previous.index !== rows().indexOf(previous.row)) moved(previous.row, previous.index);
        };
        holder.addEventListener("pointerup", finish); holder.addEventListener("pointercancel", finish);
    }
    function ensureDialog() {
        if (dialog) return;
        dialog = document.createElement("dialog"); dialog.className = "planner-dialog plan-timing-dialog"; dialog.setAttribute("aria-labelledby", "plan-timing-title"); document.body.append(dialog);
        dialog.addEventListener("cancel", e => { e.preventDefault(); requestTimingClose(); });
        dialog.addEventListener("click",event => {
            const box=dialog.getBoundingClientRect();
            if(event.target===dialog&&(event.clientX<box.left||event.clientX>box.right||event.clientY<box.top||event.clientY>box.bottom))requestTimingClose();
        });
        dialog.addEventListener("close", () => { if (changed) document.dispatchEvent(new CustomEvent("planner:timing-closed", { detail: view })); });
    }
    // Fetch the current tree/version when opening Times & order, optionally scrolling to a
    // particular owned placement.
    async function open(kind, id, key = "root") {
        if (busy) return false;
        busy = true;
        ensureDialog(); blocked = false; changed = false; silentMove = false;
        dialog.innerHTML = '<h2 id="plan-timing-title">Times & order</h2><p role="status">Loading…</p><div class="dialog-actions"><button class="btn btn-outline-secondary" data-timing-close>Close</button></div>';
        dialog.querySelector("[data-timing-close]").onclick = () => dialog.close();
        if (!dialog.open) dialog.showModal();
        try { view = await request(`/Plans/Timing?kind=${kind}&id=${id}`); render(); restoreTimeDraft(); dialog.querySelector(`[data-key="${CSS.escape(key)}"]`)?.scrollIntoView({ block: "nearest" }); return true; }
        catch (e) { dialog.querySelector("[role=status]").textContent = e.message; return false; }
        finally { busy = false; }
    }
    // Referenced descendants are display-only. Owned nodes expose day/clock inputs and movement
    // controls; permanent lists retain order controls without times.
    function render() {
        timeDrafts = [];
        const row = (node, parent, index) => `<section class="plan-time-node ${node.readOnly ? "plan-reference-child" : ""}" data-key="${esc(node.key)}" data-sort-key="${esc(node.key)}">
            <div class="plan-time-row"><div class="plan-drag-content"><strong>${esc(node.title)}</strong><small>${esc(node.type)}</small></div>${node.readOnly ? `<span>${format(node.start)}</span>` : `<div class="plan-time-controls"><label><span class="visually-hidden">Day for ${esc(node.title)}</span><input type="number" class="form-control" min="1" max="31" step="1" data-time-day value="${Math.floor((node.start || 0) / 1440) + 1}"></label><label><span class="visually-hidden">Time for ${esc(node.title)}</span><input type="time" class="form-control" data-time-clock value="${node.start == null ? "" : format(node.start).split(" · ")[1]}"></label><button class="btn btn-sm btn-outline-secondary" data-clear-time type="button" aria-label="Clear time for ${esc(node.title)}">×</button><button type="button" class="btn btn-sm btn-primary" data-time-save>Save time</button><button type="button" class="btn btn-sm btn-outline-secondary" data-time-cancel>Cancel</button></div>`}${parent && !node.readOnly ? `<div class="plan-order-controls"><button type="button" data-drag class="btn btn-sm btn-outline-secondary drag-handle" aria-label="Drag ${esc(node.title)} to reorder">⠿</button><button type="button" class="btn btn-sm btn-outline-secondary" data-plan-arrow="-1" ${index === 0 ? "disabled" : ""} aria-label="Move ${esc(node.title)} up">↑</button><button type="button" class="btn btn-sm btn-outline-secondary" data-plan-arrow="1" ${index === parent.children.length - 1 ? "disabled" : ""} aria-label="Move ${esc(node.title)} down">↓</button></div>` : ""}</div>
            ${node.children.length ? `<div class="plan-time-children">${node.children.map((c, i) => row(c, node, i)).join("")}</div>` : ""}</section>`;
        dialog.innerHTML = `<h2 id="plan-timing-title">Times & order</h2><p class="small text-muted">Times are optional. Day 2 continues after midnight. Save each time change. Order changes apply immediately.</p><div class="plan-time-tree">${row(view.root, null, 0)}</div><p class="dialog-error text-danger" role="alert"></p><p data-timing-status role="status"></p><div class="dialog-actions"><button type="button" class="btn btn-outline-secondary" data-timing-close>Close</button></div>`;
        dialog.querySelector("[data-timing-close]").onclick = () => { if (!busy) requestTimingClose(); };
        dialog.querySelectorAll(".plan-time-node").forEach(element => {
            const node = all(view.root).find(n => n.key === element.dataset.key && n.readOnly === element.classList.contains("plan-reference-child"));
            if (node.readOnly) return;
            const parent = all(view.root).find(n => n.children.includes(node));
            if (view.root.type === "Permanent list") element.querySelectorAll(":scope > .plan-time-row .plan-time-controls").forEach(c => { c.hidden = true; });
            const clock = element.querySelector(":scope > .plan-time-row [data-time-clock]"), day = element.querySelector(":scope > .plan-time-row [data-time-day]");
            if (view.kind === "E" && node.key === "root") { day.value = 1; day.max = 1; day.readOnly = true; }
            const originalDay=day.value,originalClock=clock.value;
            const dirtyRead=()=>day.value!==originalDay||clock.value!==originalClock;
            Object.assign(dirtyRead,{key:node.key,day,clock});timeDrafts.push(dirtyRead);
            const cancelTime=()=>{day.value=originalDay;clock.value=originalClock;sessionStorage.removeItem(recoveryKey());};
            const commit = () => {
                if (!day.reportValidity() || !clock.reportValidity()) return;
                const parts=clock.value.split(":").map(Number);
                edit({action:"SetTime",key:node.key,minutes:clock.value?(Number(day.value)-1)*1440+parts[0]*60+parts[1]:null});
            };
            element.querySelector(":scope > .plan-time-row [data-time-save]").onclick=commit;
            element.querySelector(":scope > .plan-time-row [data-time-cancel]").onclick=cancelTime;
            for(const input of [day,clock]) input.onkeydown=event=>{
                if(event.key==="Enter"){event.preventDefault();commit();}
                if(event.key==="Escape"){event.preventDefault();event.stopPropagation();cancelTime();}
            };
            element.querySelector(":scope > .plan-time-row [data-clear-time]").onclick=()=>{clock.value="";};
            element.querySelectorAll(":scope > .plan-time-row [data-plan-arrow]").forEach(b => b.onclick = () => edit({ action: "Move", key: node.key, parent: parent.key, index: parent.children.indexOf(node) + Number(b.dataset.planArrow) }));
            const holder = element.querySelector(":scope > .plan-time-children");
            if (holder && node.children.every(c => !c.readOnly)) drag(holder, () => [...holder.children], (row, index) => edit({ action: "Move", key: row.dataset.key, parent: node.key, index }));
        });
    }
    // Send source and timing versions together. The server may return a preview requiring a new
    // start or explicit consent to shift later items.
    async function edit(command) {
        if (busy || blocked) return false;
        if(command.action!=="SetTime" && timeDrafts.some(read=>read())) {dialog.querySelector(".dialog-error").textContent="Save or cancel time changes before reordering items.";return false;}
        const otherTimes=timeDrafts.filter(read=>read()&&read.key!==command.key).map(read=>({key:read.key,day:read.day.value,clock:read.clock.value}));
        const restoreOthers=()=>otherTimes.forEach(saved=>{
            const node=dialog.querySelector(`[data-key="${CSS.escape(saved.key)}"]:not(.plan-reference-child)`);
            if(node){node.querySelector("[data-time-day]").value=saved.day;node.querySelector("[data-time-clock]").value=saved.clock;}
        });
        if(command.action==="SetTime") sessionStorage.setItem(recoveryKey(),JSON.stringify({...command,title:all(view.root).find(n=>n.key===command.key)?.title}));
        busy = true; dialog.querySelector(".dialog-error").textContent = ""; dialog.querySelector("[data-timing-status]").textContent = "Saving…";
        dialog.querySelectorAll("button,input").forEach(b => b.disabled = true);
        try {
            const result = await request(`/Plans/Edit?kind=${view.kind}&id=${view.id}`, { ...command, sourceVersion: view.sourceVersion, version: view.version });
            if (result.saved) { if(command.action==="SetTime")sessionStorage.removeItem(recoveryKey()); view = result.view; changed = true; document.dispatchEvent(new CustomEvent("planner:timing-saved", { detail: view })); render(); restoreOthers(); dialog.querySelector("[data-timing-status]").textContent = "All changes saved."; if (silentMove) document.dispatchEvent(new CustomEvent("planner:timing-closed", { detail: view })); return true; }
            render(); restoreTimeDraft(); restoreOthers();
            if (result.requiresTime) askTime(command, result.message);
            else if (result.requiresShifts) askShifts(command, result);
        } catch (e) { blocked = !e.status || e.status >= 500 || [409, 423].includes(e.status); render(); restoreTimeDraft(); restoreOthers(); dialog.querySelector(".dialog-error").textContent = e.message; if (silentMove && !dialog.open) dialog.showModal(); }
        finally { busy = false; if (blocked) dialog.querySelectorAll("input, [data-plan-arrow], [data-clear-time], [data-time-save], [data-drag]").forEach(b => b.disabled = true); }
        return false;
    }
    function restoreTimeDraft() {
        let saved;try{saved=JSON.parse(sessionStorage.getItem(recoveryKey()));}catch{}if(!saved)return;
        const node=dialog.querySelector(`[data-key="${CSS.escape(saved.key)}"]:not(.plan-reference-child)`);
        if(node){
            const minutes=saved.minutes;
            node.querySelector("[data-time-day]").value=minutes==null?1:Math.floor(minutes/1440)+1;
            node.querySelector("[data-time-clock]").value=minutes==null?"":String(Math.floor(minutes%1440/60)).padStart(2,"0")+":"+String(minutes%60).padStart(2,"0");
        }
        dialog.querySelector("[data-timing-status]").textContent=`Review the unconfirmed time change for ${saved.title || "this item"}. Nothing is submitted automatically.`;
    }
    function prompt(title, content, onsubmit, label) {
        const modal = document.createElement("dialog"); modal.className = "planner-dialog"; modal.innerHTML = `<form><h2>${esc(title)}</h2>${content}<div class="dialog-actions"><button type="button" class="btn btn-outline-secondary" data-cancel>Cancel</button><button class="btn btn-primary" type="submit">${esc(label)}</button></div></form>`; document.body.append(modal);
        modal.querySelector("[data-cancel]").onclick = () => modal.close(); modal.addEventListener("close", () => modal.remove());
        modal.querySelector("form").onsubmit = event => { event.preventDefault(); const form = modal.querySelector("form"); const data = new FormData(form); modal.close(); onsubmit(data); }; modal.showModal();
    }
    // A move that breaks chronological order needs a replacement start time; keep the original move
    // command while asking for that value.
    function askTime(command, message) {
        const node = all(view.root).find(n => n.key === command.key);
        prompt("Choose a new start", `<p>${esc(message)}</p><label class="form-label">Day<input class="form-control" name="day" type="number" min="1" max="31" value="${Math.floor((node.start || 0) / 1440) + 1}" required></label><label class="form-label ms-3">Time<input class="form-control" name="time" type="time" value="${node.start == null ? "09:00" : format(node.start).split(" · ")[1]}" required></label>`, values => {
            const parts = values.get("time").split(":").map(Number); edit({ ...command, minutes: (Number(values.get("day")) - 1) * 1440 + parts[0] * 60 + parts[1] });
        }, "Continue");
    }
    // Compare the returned repaired preview with the current tree and resubmit the same command only
    // after explicit shift confirmation.
    function askShifts(command, result) {
        const before = new Map(all(view.root).filter(n => !n.readOnly).map(n => [n.key, n.start]));
        const changes = all(result.view.root).filter(n => !n.readOnly && before.get(n.key) !== n.start);
        prompt("Shift conflicting times?", `<p>${esc(result.message)}</p><ul class="plan-shift-preview">${changes.map(n => `<li><strong>${esc(n.title)}</strong><span>${format(before.get(n.key))} → ${format(n.start)}</span></li>`).join("")}</ul>`, () => edit({ ...command, confirmShifts: true }), "Shift times");
    }
    // The regular editor can request a timing-aware move without first opening the dialog; conflicts
    // still use the same visible confirmation flow.
    async function move(kind, id, key, parent, index) {
        if (busy) return false;
        busy = true;
        ensureDialog(); blocked = false; changed = false; silentMove = true;
        try { view = await request(`/Plans/Timing?kind=${kind}&id=${id}`); render(); busy = false; return await edit({ action: "Move", key, parent, index }); }
        catch (e) { busy = false; await open(kind, id, key); dialog.querySelector(".dialog-error")?.append(document.createTextNode(e.message)); return false; }
    }
    document.addEventListener("click", e => { const b = e.target.closest("[data-plan-open]"); if (b) open(b.dataset.planKind, Number(b.dataset.planId), b.dataset.planKey || "root"); });
    return { open, move, drag, format, request };
})();
