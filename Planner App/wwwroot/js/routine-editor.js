// Planner App/wwwroot/js/routine-editor.js
// Routine details editor. MVC returns refreshed Razor fragments after API-backed commands; delegated
// events survive replacement. Uses PlannerTiming for timed ordering, PlannerEntries for dialog
// autosave and PlannerExerciseCatalogue for gym items.

// The MVC endpoint saves one command through API -> business -> stored procedure,
// then returns a freshly rendered partial. Event delegation survives that refresh.
(() => {
    "use strict";
    const editor = document.querySelector("#routine-editor");
    if (!editor) return;
    const $ = selector => document.querySelector(selector);
    const content = () => $("#routine-content");
    const toggle = $("#edit-toggle");
    const errorBox = $("#editor-error");
    const status = $("#editor-status");
    const clipboardKey = "planner.itemClipboard.v1";
    let editing = false, saving = false, needsReload = false, inline = null;
    let menu = null, submenu = null, menuTrigger = null, localClipboard = null;
    let itemCommand, pickerCommand, reorderParent, removeCommand, itemAuto;
    let pickerAbort = null, pickerSequence = 0;
    const dialogs = [...document.querySelectorAll(".planner-dialog")];
    const recoveryKey = "planner.routine.command." + content().dataset.routineId;
    const draftUrl = () => {
        const back=new URL(location.href);back.searchParams.delete("edit");
        return "/Drafts/Edit?"+new URLSearchParams({kind:"R",sourceId:content().dataset.routineId,returnUrl:back.pathname+back.search});
    };
    if(new URLSearchParams(location.search).get("edit")==="true"){location.replace(draftUrl());return;}
    toggle.addEventListener("click",event=>{event.preventDefault();event.stopImmediatePropagation();location.href=draftUrl();},true);
    editor.addEventListener("click", event => {
        if (event.target.closest("[data-edit-routine-empty]")) toggle.click();
    });

    function showRecovery() {
        document.querySelector("#routine-recovery")?.remove();
        let stored; try { stored = JSON.parse(sessionStorage.getItem(recoveryKey)); } catch {}
        if (!stored) return;
        const panel = document.createElement("details"); panel.id = "routine-recovery"; panel.className = "alert alert-warning";
        const heading = document.createElement("summary"); heading.textContent = "Review an unconfirmed routine change";
        const explanation = document.createElement("p"); explanation.textContent = "Check the saved routine before trying again. This copy is for review; nothing is submitted automatically.";
        const values = document.createElement("pre"); values.textContent = JSON.stringify(stored, null, 2); values.style.whiteSpace = "pre-wrap"; values.style.overflowWrap = "anywhere";
        const discard = document.createElement("button"); discard.type = "button"; discard.className = "btn btn-danger"; discard.textContent = "Discard changes";
        discard.onclick = () => { sessionStorage.removeItem(recoveryKey); panel.remove(); };
        panel.append(heading,explanation,values,discard); status.after(panel);
    }
    showRecovery();

    function announce(message) { status.textContent = message; }
    function showError(message) {
        errorBox.hidden = false;
        errorBox.querySelector("span").textContent = message;
    }
    function clearError() { errorBox.hidden = true; }
    // Toggle editor-only controls without changing content; any active inline field must be
    // committed or cancelled before leaving edit mode.
    function setEditing(value) {
        editing = value;
        editor.classList.toggle("is-editing", value);
        $("#mode-label").textContent = value ? "Edit mode" : "View mode";
        toggle.setAttribute("aria-label", value ? "Save and finish editing" : "Edit routine");
        toggle.title = toggle.getAttribute("aria-label");
        toggle.setAttribute("aria-pressed", String(value));
        const url = new URL(location.href);
        if (value) url.searchParams.set("edit", "true");
        else url.searchParams.delete("edit");
        history.replaceState(history.state, "", url);
        content().querySelectorAll("[data-editable]").forEach(element => {
            element.tabIndex = value || element.dataset.editable==="routine" ? 0 : -1;
            element.title = value ? (matchMedia("(pointer: coarse)").matches ? "Tap to edit; Enter to save" : "Double-click or press F2 to edit") : "";
        });
        if (!value) closeMenus();
        addCards();
        attachTiming();
    }
    toggle.hidden = false;
    setEditing(new URLSearchParams(location.search).get("edit")?.toLowerCase() === "true");
    // Day Plan carries the source placement key. Titles and reused step content are not unique.
    const sourceKey = new URLSearchParams(location.search).get("item");
    if (sourceKey) {
        const item = [...content().querySelectorAll(".routine-item")].find(item => itemKey(item) === sourceKey);
        const target = item || content().querySelector("h1");
        if (item) {
            item.classList.add("routine-source-target");
            announce("Selected step highlighted.");
        } else {
            announce("This item is no longer available. The routine is shown.");
        }
        target.tabIndex = -1;
        target.focus({ preventScroll: true });
        target.scrollIntoView({ block: "center" });
    }

    // The clipboard stores a per-tab source identity, not an old content snapshot. SQL copies the
    // current source when Paste is confirmed.
    function getClipboard() {
        try { localClipboard = JSON.parse(sessionStorage.getItem(clipboardKey)) || localClipboard; }
        catch { /* In-memory copying remains available if storage is disabled. */ }
        return localClipboard && ["Step", "Container", "Routine", "Exercise"].includes(localClipboard.kind)
            && Number.isSafeInteger(localClipboard.id) && localClipboard.id > 0 ? localClipboard : null;
    }
    function canPaste() {
        const copied = getClipboard();
        return copied && ((content().dataset.type === "Gym") === (copied.kind === "Exercise"));
    }
    function clearClipboard() {
        localClipboard = null;
        try { sessionStorage.removeItem(clipboardKey); } catch { }
    }
    function copyItem(item) {
        localClipboard = { kind: item.dataset.kind, id: Number(item.dataset.contentId) };
        try { sessionStorage.setItem(clipboardKey, JSON.stringify(localClipboard)); } catch { }
        announce(`Copied ${item.dataset.text}. Choose where to paste it.`);
    }
    function directItems(list) { return [...list.children].filter(node => node.matches(".routine-item")); }
    // Every owned list has a visible trailing insertion point. Positions count placements only,
    // so these controls also survive reorder operations without becoming items themselves.
    function addCards() {
        content().querySelectorAll(".item-list").forEach(list => {
            let card = list.querySelector(":scope > .editor-add-card");
            if (!card) {
                card = document.createElement("div");
                card.className = "editor-add-card edit-only";
                const label = document.createElement("p");
                label.className = "editor-add-label";
                label.textContent = list.dataset.parent ? "Add to " + list.dataset.parentName : "Add an item";
                const actions = document.createElement("div");
                actions.className = "editor-add-actions";
                const kinds = content().dataset.type === "Gym"
                    ? [["Exercise", "Add exercise"]]
                    : [["Step", "Add step"], ["Container", "Add container"], ["Routine", "Add routine reference"]];
                for (const [kind, text] of kinds) {
                    const button = document.createElement("button");
                    button.type = "button";
                    button.className = "btn btn-outline-primary";
                    button.dataset.addKind = kind;
                    button.textContent = text;
                    actions.append(button);
                }
                card.append(label, actions);
            }
            list.append(card);
        });
    }
    editor.addEventListener("click", event => {
        const button = event.target.closest("[data-add-kind]");
        if (!button || !editing || saving || needsReload) return;
        const list = button.closest(".item-list");
        beginAdd(button.dataset.addKind, parentOf(list), directItems(list).length + 1);
    });
    function findList(parent) {
        return content().querySelector(`.item-list[data-parent="${parent ?? ""}"]`);
    }
    function parentOf(list) { return list.dataset.parent ? Number(list.dataset.parent) : null; }
    // Editor commands identify the placement within its owning parent, distinct from a
    // step/container/reference content ID.
    function placement(item) { return { parentContainerId: parentOf(item.parentElement), itemId: Number(item.dataset.itemId) }; }
    function itemKey(item) { return (item.parentElement.dataset.parent ? "c" : "r") + item.dataset.itemId; }
    function parentKey(list) { return list.dataset.parent ? itemKey(list.closest(".routine-item")) : "root"; }
    // Attach timing-aware movement to owned sibling lists; referenced descendants remain owned by
    // their separate routine.
    function attachTiming() {
        content().querySelectorAll(".item-list").forEach(list => {
            directItems(list).forEach(item => {
                if (!item.querySelector(":scope > [data-routine-drag]")) {
                    const button = document.createElement("button"); button.type = "button"; button.className = "btn btn-sm btn-outline-secondary drag-handle edit-only routine-drag-handle"; button.dataset.drag = ""; button.dataset.routineDrag = ""; button.textContent = "⠿"; button.setAttribute("aria-label", `Drag ${item.dataset.text} to reorder`); item.dataset.sortKey = itemKey(item); item.prepend(button);
                }
            });
            if (list.dataset.dragWired) return; list.dataset.dragWired = "true";
            PlannerTiming.drag(list, () => directItems(list), (item, index) => {
                if (!editing || saving) return;
                if (content().dataset.type === "Gym") { const siblings = directItems(list); siblings.splice(siblings.indexOf(item), 1); siblings.splice(index, 0, item); apply({ action: "Reorder", order: siblings.map(i => Number(i.dataset.itemId)) }); }
                else PlannerInlineTiming.move("R", Number(content().dataset.routineId), itemKey(item), parentKey(list), index);
            });
        });
        PlannerTiming.request(`/Plans/Timing?kind=R&id=${content().dataset.routineId}`).then(view => { if (view.sourceVersion === content().dataset.version) timingHints(view); }).catch(error => showError(error.message));
    }
    function timingHints(view) {
        content().querySelectorAll(".plan-time-hint,.root-time-hint").forEach(e=>e.remove());
        if(content().dataset.type==="Gym")return;
        if(editing)PlannerInlineTiming.mount("R",view.id,editor,(key,node)=>node.readOnly?null:key==="root"?content().querySelector(".routine-heading"):
            [...content().querySelectorAll(".routine-item")].find(item=>itemKey(item)===key)).catch(e=>showError(e.message));
        else PlannerInlineTiming.unmount();
    }
    document.addEventListener("planner:inline-timing-saved", event => {
        const view = event.detail; if (view.kind !== "R" || view.id !== Number(content().dataset.routineId)) return;
        content().dataset.version = view.sourceVersion;
        function reorder(node, list) {
            if (!list) return;
            for (const child of node.children) {
                if (child.readOnly) continue;
                const item = directItems(list).find(item => itemKey(item) === child.key); if (!item) continue; list.append(item);
                if (child.type === "Container") reorder(child, item.querySelector(":scope > .item-list"));
            }
        }
        reorder(view.root, findList(null)); addCards(); timingHints(view); announce("All changes saved.");
    });

    // One command saves through MVC/API/SQL, then MVC supplies fresh HTML. Keep save acknowledgement
    // separate from fragment replacement.
    async function apply(command) {
        if (saving || needsReload) return false;
        if(PlannerInlineTiming.dirty){showError("Save or cancel planned-time changes first.");return false;}
        saving = true;
        sessionStorage.setItem(recoveryKey, JSON.stringify({...command, expectedVersion:content().dataset.version}));
        closeMenus();
        clearError();
        announce("Saving…");
        const disabled = new Map([...document.querySelectorAll("#routine-editor button, .planner-dialog button, .planner-dialog input, .planner-dialog select")]
            .map(element => [element, element.disabled]));
        disabled.forEach((_, element) => { element.disabled = true; });
        editor.classList.add("is-saving");
        editor.setAttribute("aria-busy", "true");
        let response, saved = false;
        try {
            response = await fetch(editor.dataset.editUrl, {
                method: "POST",
                headers: { "Content-Type": "application/json", "RequestVerificationToken": editor.querySelector('input[name="__RequestVerificationToken"]').value },
                body: JSON.stringify({ ...command, expectedVersion: content().dataset.version })
            });
            // The saved header is authoritative even if the following fragment read fails. Clear a
            // one-use Paste clipboard once its write is acknowledged.
            saved = response.headers.get("X-Planner-Saved") === "true";
            if (saved && command.action === "Paste") clearClipboard();
            if (saved) { sessionStorage.removeItem(recoveryKey); showRecovery(); }
            if (!response.ok) {
                const problem = await response.json().catch(() => ({}));
                throw new Error(problem.detail || "The change could not be saved. Reload before trying again.");
            }
            if (command.action === "DeleteRoutine") {
                clearClipboard(); inline = null;
                location.href = "/Routines/Search";
                return true;
            }
            const fragment = document.createElement("template");
            fragment.innerHTML = await response.text(); // Trusted, HTML-encoded MVC partial.
            const updated = fragment.content.querySelector("#routine-content");
            if (!updated?.dataset.version) throw new Error("The change was saved, but the page could not refresh. Please reload.");
            content().replaceWith(updated);
            sessionStorage.removeItem(recoveryKey); showRecovery();
            document.title = `${updated.querySelector("h1").textContent} - Planner`;
            setEditing(editing);
            announce("All changes saved.");
            return true;
        } catch (error) {
            // A transport/server failure or confirmed save with a broken refresh requires reloading;
            // never blindly replay an insertion or copy.
            needsReload = !response || response.status >= 500 || [401,409,423].includes(response.status) || saved;
            showRecovery();
            const message = !response ? "The connection was interrupted. Reload to check whether your change was saved before trying again." : error.message;
            showError(message);
            const openDialog = dialogs.find(dialog => dialog.open);
            if (openDialog) openDialog.querySelector(".dialog-error").textContent = message;
            announce(saved ? "Change saved. Reload required." : "Change not confirmed.");
            return false;
        } finally {
            saving = false;
            disabled.forEach((wasDisabled, element) => { element.disabled = wasDisabled; });
            toggle.disabled = needsReload;
            editor.classList.remove("is-saving");
            editor.removeAttribute("aria-busy");
        }
    }

    function closeMenus(restoreFocus = false) {
        submenu?.remove(); submenu = null;
        menu?.remove(); menu = null;
        menuTrigger?.setAttribute("aria-expanded", "false");
        if (restoreFocus) menuTrigger?.focus();
        menuTrigger = null;
    }
    // Place fixed menus within viewport bounds, flipping nested submenus when the normal side would
    // be clipped.
    function positionMenu(element, anchor, nested = false) {
        const gap = 4, margin = 8;
        const rect = anchor.getBoundingClientRect();
        const width = element.getBoundingClientRect().width;
        let left = nested ? rect.right + gap : rect.right - width;
        if (nested && left + width > innerWidth - margin) left = rect.left - width - gap;
        left = Math.max(margin, Math.min(left, innerWidth - width - margin));
        let top = nested ? rect.top : rect.bottom + gap;
        const height = element.getBoundingClientRect().height;
        if (top + height > innerHeight - margin) top = nested ? innerHeight - height - margin : rect.top - height - gap;
        element.style.left = `${left}px`;
        element.style.top = `${Math.max(margin, top)}px`;
    }
    function makeMenu() {
        const element = document.createElement("div");
        element.className = "planner-menu";
        element.setAttribute("role", "menu");
        document.body.append(element);
        return element;
    }
    function menuButton(target, label, action) {
        const button = document.createElement("button");
        button.type = "button";
        button.setAttribute("role", "menuitem");
        button.textContent = label;
        const hideSubmenu = () => {
            if (target !== menu) return;
            submenu?.remove(); submenu = null;
            menu.querySelectorAll("[aria-expanded]").forEach(node => node.setAttribute("aria-expanded", "false"));
        };
        button.addEventListener("pointerenter", hideSubmenu);
        button.addEventListener("focus", hideSubmenu);
        button.addEventListener("click", () => { closeMenus(); action(); });
        target.append(button);
        return button;
    }
    function addSubmenu(label, parent, position) {
        // A gym routine has just one item type; open its editor directly.
        if (content().dataset.type === "Gym") {
            menuButton(menu, label.replace("Item", "Exercise"), () => beginAdd("Exercise", parent, position));
            return;
        }
        const button = document.createElement("button");
        button.type = "button";
        button.setAttribute("role", "menuitem");
        button.setAttribute("aria-haspopup", "menu");
        button.setAttribute("aria-expanded", "false");
        const text = document.createElement("span"); text.textContent = label;
        const arrow = document.createElement("span"); arrow.textContent = "›"; arrow.setAttribute("aria-hidden", "true");
        button.append(text, arrow); menu.append(button);
        const open = (focus = false) => {
            submenu?.remove();
            menu.querySelectorAll("[aria-expanded]").forEach(node => node.setAttribute("aria-expanded", "false"));
            button.setAttribute("aria-expanded", "true");
            submenu = makeMenu();
            submenu.dataset.submenu = "true";
            const kinds = content().dataset.type === "Gym" ? ["Exercise"] : ["Routine", "Container", "Step"];
            kinds.forEach(kind => menuButton(submenu, kind, () => beginAdd(kind, parent, position)));
            if (canPaste()) menuButton(submenu, "Paste Item", () => paste(parent, position));
            submenu.addEventListener("keydown", event => {
                if (event.key === "ArrowLeft") { event.preventDefault(); submenu.remove(); submenu = null; button.setAttribute("aria-expanded", "false"); button.focus(); }
            });
            positionMenu(submenu, button, true);
            if (focus) submenu.firstElementChild.focus();
        };
        button.addEventListener("pointerenter", () => open());
        button.addEventListener("click", () => open(true));
        button.addEventListener("keydown", event => { if (event.key === "ArrowRight") { event.preventDefault(); open(true); } });
    }
    function paste(parent, position) {
        const copied = getClipboard();
        if (copied && canPaste()) void apply({ action: "Paste", kind: copied.kind, sourceId: copied.id, parentContainerId: parent, position });
    }
    function openMenu(trigger) {
        if (saving || needsReload || (!editing && trigger.closest(".routine-item"))) return;
        if (inline) { announce("Press Enter to save the text, or Escape to cancel first."); inline.input.focus(); return; }
        if (menuTrigger === trigger) { closeMenus(); return; }
        closeMenus();
        menuTrigger = trigger; trigger.setAttribute("aria-expanded", "true");
        menu = makeMenu();
        const item = trigger.closest(".routine-item");
        if (!item) {
            if (editing) {
            const list = findList(null);
            addSubmenu(`Add Item to ${list.dataset.parentName}`, null, directItems(list).length + 1);
            if(content().dataset.type==="Gym")menuButton(menu, "Reorder Routine", () => beginReorder(null));
            if (canPaste()) menuButton(menu, "Paste Item", () => paste(null, directItems(list).length + 1));
            }
            menuButton(menu,"Add to schedule",()=>PlannerSchedule.open("R",Number(content().dataset.routineId),{after:()=>location.reload()}).catch(e=>showError(e.message)));
            menuButton(menu, "Rename routine", () => beginInline(content().querySelector("h1")));
            menuButton(menu, "Delete or retire routine", beginDeleteRoutine).classList.add("menu-danger");
        } else {
            const list = item.parentElement, parent = parentOf(list), siblings = directItems(list), index = siblings.indexOf(item);
            addSubmenu("Add Item Above", parent, index + 1);
            addSubmenu("Add Item Below", parent, index + 2);
            if (item.dataset.kind === "Container") {
                const childList = item.querySelector(":scope > .item-list");
                addSubmenu(`Add Item to ${item.dataset.text}`, Number(item.dataset.contentId), directItems(childList).length + 1);
                menuButton(menu, "Rename Container", () => beginInline(item.querySelector(":scope > [data-editable]")));
            }
            if (item.dataset.kind === "Step") menuButton(menu, "Alter Step", () => beginInline(item.querySelector("[data-editable]")));
            if (item.dataset.kind === "Exercise") menuButton(menu, "Alter Exercise", () => beginExercise(item));
            if (index > 0) menuButton(menu, "Move Item Up", () => moveItem(item, -1));
            if (index < siblings.length - 1) menuButton(menu, "Move Item Down", () => moveItem(item, 1));
            if (content().dataset.type==="Gym" && item.dataset.kind === "Container") menuButton(menu, "Reorder Container", () => beginReorder(Number(item.dataset.contentId)));
            menuButton(menu, "Copy Item", () => copyItem(item));
            if (canPaste()) menuButton(menu, "Paste Item", () => paste(parent, index + 2)).title = "Paste below this item";
            menuButton(menu, "Remove Item", () => beginRemove(item)).classList.add("menu-danger");
        }
        positionMenu(menu, trigger);
        menu.firstElementChild.focus({ preventScroll: true });
    }
    document.addEventListener("click", event => {
        const trigger = event.target.closest(".item-menu-trigger");
        if (trigger) { openMenu(trigger); return; }
        if (!event.target.closest(".planner-menu")) closeMenus();
    });
    document.addEventListener("keydown", event => {
        if (!event.target.closest(".planner-menu")) return;
        if (event.key === "Escape") { event.preventDefault(); closeMenus(true); return; }
        const buttons = [...event.target.closest(".planner-menu").querySelectorAll("button")];
        const index = buttons.indexOf(document.activeElement);
        const next = event.key === "ArrowDown" ? (index + 1) % buttons.length : event.key === "ArrowUp" ? (index + buttons.length - 1) % buttons.length : event.key === "Home" ? 0 : event.key === "End" ? buttons.length - 1 : null;
        if (next !== null) { event.preventDefault(); buttons[next].focus(); }
    });
    document.addEventListener("focusin", event => { if (menu && !event.target.closest(".planner-menu, .item-menu-trigger")) closeMenus(); });
    window.addEventListener("resize", () => closeMenus());
    window.addEventListener("scroll", event => { if (!event.target.closest?.(".planner-menu")) closeMenus(); }, true);

    // Replace only the selected text node with a temporary field, preserving the original value for
    // Escape/cancel.
    function beginInline(element) {
        if ((!editing && element?.dataset.editable !== "routine") || saving || needsReload || !element) return;
        if (inline) { inline.input.focus(); return; }
        closeMenus();
        if(element.dataset.editable==="routine"&&!editing){
            PlannerActions.inlineTitle(element,"R",Number(content().dataset.routineId),content().dataset.version,()=>location.reload());
            return;
        }
        if (element.dataset.editable === "exercise") { beginExercise(element.closest(".routine-item")); return; }
        const original = element.textContent;
        const input = document.createElement("input");
        input.className = "form-control inline-input";
        input.value = original;
        input.maxLength = element.dataset.editable === "routine" ? 150 : 75;
        input.setAttribute("aria-label", element.dataset.label);
        const item = element.closest(".routine-item");
        inline = { input, element, original, command: item ? { action: "RenameItem", ...placement(item) } : { action: "RenameRoutine" } };
        element.replaceChildren(input); input.focus(); input.select();
        input.addEventListener("keydown", async event => {
            if (event.isComposing) return;
            if (event.key === "Escape" && !saving) { event.preventDefault(); cancelInline(); }
            if (event.key === "Enter") { event.preventDefault(); await commitInline(); }
        });
    }
    function cancelInline() {
        const current = inline; inline = null;
        current.element.textContent = current.original;
        clearError();
        current.element.focus(); announce("Text edit cancelled.");
    }
    // Resolve the correct rename action from the editable target and restore it from the refreshed
    // fragment only after acknowledgement.
    async function commitInline() {
        if (saving) return false;
        if (!inline) return true;
        const current = inline, value = current.input.value.trim();
        if (!value) { showError("Enter some text before saving."); current.input.focus(); return false; }
        if (value === current.original) { cancelInline(); return true; }
        current.input.readOnly = true;
        if (await apply({ ...current.command, value })) { inline = null; return true; }
        current.input.readOnly = false; current.input.focus(); return false;
    }
    editor.addEventListener("dblclick", event => beginInline(event.target.closest("[data-editable]")));
    editor.addEventListener("click", event => {
        if ((event.target.dataset.editable==="routine" || matchMedia("(pointer: coarse)").matches) && !event.target.closest("input,select,button,a"))
            beginInline(event.target.closest("[data-editable]"));
    });
    editor.addEventListener("keydown", event => {
        if ((event.key === "F2" || event.key==="Enter" && event.target.dataset.editable==="routine") && event.target.matches("[data-editable]")) { event.preventDefault(); beginInline(event.target); }
    });
    toggle.addEventListener("click", async () => {
        if (saving || needsReload) return;
        if(PlannerInlineTiming.dirty){showError("Save or cancel planned-time changes first.");return;}
        if (editing && !await commitInline()) return;
        setEditing(!editing);
        announce(editing ? "Editing enabled." : "All changes saved. View mode.");
    });
    editor.addEventListener("click", event => {
        if (event.target.closest("a") && !event.target.closest("#editor-error") && (saving || inline)) {
            event.preventDefault(); event.stopPropagation();
            announce(saving ? "Wait for saving to finish before leaving." : "Press Enter to save the text, or Escape to cancel before leaving.");
            inline?.input.focus();
        }
    }, true);
    window.addEventListener("beforeunload", event => {
        if (saving || content().querySelector("h1 input") || (inline && inline.input.value !== inline.original) || dialogs.some(dialog => dialog.open && dialog._plannerDirty?.())) { event.preventDefault(); event.returnValue = ""; }
    });

    function dialogDraft(dialog) {
        if(dialog.id === "reorder-dialog") return JSON.stringify([...$("#reorder-list").children].map(row=>row.dataset.id));
        return dialog.id === "item-dialog" ? PlannerEntries.draftSnapshot(dialog) : "";
    }
    function requestDialogClose(dialog) {
        if(saving) return;
        if(dialog.id === "item-dialog" && itemAuto) { finishItem(); return; }
        if(!dialog._plannerDirty?.()) { dialog.close(); return; }
        const prompt=PlannerEntries.confirm("Discard unsaved changes?","Keep editing to finish this routine change, or discard the unsaved draft.",
            ()=>{PlannerEntries.close();dialog.close();},"Discard changes",true,{local:true,onCancel:()=>PlannerEntries.close()});
        prompt.querySelector("[data-entry-close]").textContent="Keep editing";
    }
    function openDialog(dialog) {
        closeMenus();
        dialog.querySelector(".dialog-error").textContent = "";
        const baseline=dialogDraft(dialog);
        dialog._plannerDirty=()=>dialogDraft(dialog)!==baseline;
        dialog.showModal();
    }
    dialogs.forEach(dialog => {
        dialog.querySelectorAll("[data-close-dialog]").forEach(button => button.addEventListener("click", () => requestDialogClose(dialog)));
        dialog.addEventListener("cancel", event => { event.preventDefault(); requestDialogClose(dialog); });
        dialog.addEventListener("click",event=>{
            const box=dialog.getBoundingClientRect();
            if(event.target===dialog&&(event.clientX<box.left||event.clientX>box.right||event.clientY<box.top||event.clientY>box.bottom))requestDialogClose(dialog);
        });
        dialog.addEventListener("close", () => {
            if (dialog.id === "routine-picker") { pickerAbort?.abort(); ++pickerSequence; }
            toggle.focus({ preventScroll: true });
        });
    });
    function beginAdd(kind, parent, position) {
        const command = { action: "Add", kind, parentContainerId: parent, position };
        if (kind === "Routine") {
            pickerCommand = command;
            $("#picker-form").reset();
            openDialog($("#routine-picker"));
            void loadPicker(1);
            return;
        }
        itemCommand = command;
        configureItemDialog(kind, `Add ${kind.toLowerCase()}`);
    }
    // The same dialog handles steps, containers and exercise prescriptions; shared autosave submits
    // the corresponding editor command.
    function configureItemDialog(kind, title, item = null) {
        itemAuto?.dispose(); itemAuto = null;
        $("#item-auto-status")?.remove();
        $("#item-form [type=submit]").hidden = false;
        $("#item-form [data-close-dialog]").textContent = "Cancel";
        $("#item-form").reset();
        $("#item-dialog-title").textContent = title;
        $("#item-text-label").textContent = kind === "Step" ? "Step text" : kind === "Exercise" ? "Exercise" : "Container name";
        $("#item-text").maxLength = kind === "Exercise" ? 150 : 75;
        $("#item-text").value = item?.dataset.text || "";
        const exercise = kind === "Exercise";
        $("#item-text").hidden = exercise;
        $("#item-text").disabled = exercise;
        $("#item-text-label").hidden = exercise;
        $("#routine-exercise-choice").hidden = !exercise;
        $("#routine-exercise-select").required = exercise;
        $("#routine-exercise-select").disabled = !exercise;
        if (exercise) PlannerExerciseCatalogue.wire($("#routine-exercise-select"), null,
            selected => { $("#item-text").value = selected.name; }, item?.dataset.text)
            .then(() => $("#routine-exercise-select").focus())
            .catch(error => { $("#item-dialog .dialog-error").textContent = error.message; });
        $("#exercise-fields").hidden = kind !== "Exercise";
        $("#exercise-fields").querySelectorAll("input").forEach(input => { input.disabled = kind !== "Exercise"; input.required = kind === "Exercise"; });
        if (item) {
            $("#exercise-weight").value = item.dataset.weight;
            $("#exercise-sets").value = item.dataset.sets;
            $("#exercise-rest-minutes").value = Math.floor(Number(item.dataset.rest) / 60);
            $("#exercise-rest-seconds").value = Number(item.dataset.rest) % 60;
        }
        openDialog($("#item-dialog"));
        if (item && kind === "Exercise") {
            const status = document.createElement("p"); status.id = "item-auto-status"; status.className = "save-state"; status.setAttribute("role", "status"); $("#item-form .dialog-actions").before(status);
            itemAuto = PlannerEntries.autosave($("#item-form"), () => {
                if (!$("#item-form").checkValidity() || !$("#item-text").value.trim()) return null;
                return { ...itemCommand, value: $("#item-text").value.trim(), weight: Number($("#exercise-weight").value), sets: Number($("#exercise-sets").value), restAfterSets: Number($("#exercise-rest-minutes").value) * 60 + Number($("#exercise-rest-seconds").value) };
            }, async command => { if (!await apply(command)) throw Error("Changes could not be confirmed. Reload before editing again."); }, status);
            $("#item-form [type=submit]").hidden = true;
            $("#item-form [data-close-dialog]").textContent = "Close";
        }
        if (!exercise) $("#item-text").focus();
    }
    function beginExercise(item) {
        itemCommand = { action: "UpdateExercise", kind: "Exercise", ...placement(item) };
        configureItemDialog("Exercise", "Alter exercise", item);
    }
    $("#item-form").addEventListener("submit", async event => {
        event.preventDefault();
        if (itemAuto) { await finishItem(); return; }
        const command = { ...itemCommand, value: $("#item-text").value.trim() };
        if (command.kind === "Exercise") Object.assign(command, { weight: Number($("#exercise-weight").value), sets: Number($("#exercise-sets").value), restAfterSets: Number($("#exercise-rest-minutes").value) * 60 + Number($("#exercise-rest-seconds").value) });
        if (await apply(command)) $("#item-dialog").close();
    });
    async function finishItem() { if (itemAuto && await itemAuto.flush()) { itemAuto.dispose(); itemAuto = null; $("#item-dialog").close(); } }
    $("#item-dialog").addEventListener("click", event => { if (itemAuto && event.target.closest("[data-close-dialog]")) { event.stopImmediatePropagation(); finishItem(); } }, true);
    $("#item-dialog").addEventListener("cancel", event => { if (itemAuto) { event.preventDefault(); finishItem(); } });

    // Picker state retains the destination parent/position while paginated requests search for an
    // independent routine to reference.
    async function loadPicker(page) {
        pickerAbort?.abort(); pickerAbort = new AbortController();
        const sequence = ++pickerSequence;
        $("#picker-results").replaceChildren();
        $("#picker-status").textContent = "Loading routines…";
        $("#picker-pages").replaceChildren();
        $("#routine-picker .dialog-error").textContent = "";
        const query = new URLSearchParams({ name: $("#picker-name").value, typeCode: $("#picker-type").value, page });
        try {
            const response = await fetch(`${editor.dataset.pickerUrl}?${query}`, { signal: pickerAbort.signal });
            const result = await response.json();
            if (!response.ok) throw new Error(result.detail || "Routines could not be loaded.");
            if (sequence !== pickerSequence) return;
            $("#picker-status").textContent = result.totalCount ? `${result.totalCount} routines found. Select one to add it.` : "No routines matched. Try another search.";
            const linked = directItems(findList(pickerCommand.parentContainerId)).filter(item => item.dataset.kind === "Routine").map(item => Number(item.dataset.contentId));
            for (const routine of result.items) {
                const button = document.createElement("button"); button.type = "button";
                button.className = `routine-card routine-card-link ${routine.typeCode === "Gym" ? "routine-card--gym" : "routine-card--regular"}`;
                const type = document.createElement("span"); type.className = "routine-type"; type.textContent = routine.typeCode;
                const name = document.createElement("h3"); name.textContent = routine.name; name.title = routine.name;
                const date = document.createElement("p"); date.className = "routine-card-date";
                date.textContent = `${routine.modifiedOnUtc ? "Last modified" : "Created"}: ${(routine.modifiedOnUtc || routine.createdOnUtc).slice(0, 10)}`;
                button.append(type, name, date);
                button.disabled = routine.id === Number(content().dataset.routineId) || linked.includes(routine.id);
                if (button.disabled) {
                    const reason = document.createElement("small"); reason.textContent = routine.id === Number(content().dataset.routineId) ? "This routine" : "Already in this container or routine";
                    button.append(reason);
                }
                button.addEventListener("click", async () => { if (await apply({ ...pickerCommand, sourceId: routine.id })) $("#routine-picker").close(); });
                $("#picker-results").append(button);
            }
            PlannerUi.pages($("#picker-pages"), page, result.totalPages, loadPicker);
        } catch (error) {
            if (error.name !== "AbortError" && sequence === pickerSequence) $("#picker-status").textContent = error.message || "Routines could not be loaded.";
        }
    }
    const stopPickerSearch=PlannerUi.liveSearch($("#picker-name"),()=>loadPicker(1),()=>{pickerSequence++;pickerAbort?.abort();});
    $("#picker-type").addEventListener("change",()=>{stopPickerSearch();loadPicker(1);});
    $("#picker-form").addEventListener("submit", event => { event.preventDefault(); void loadPicker(1); });

    // Regular routines route moves through Times & order so overlaps can request confirmation; gym
    // prescriptions use their ordinary sibling order.
    async function moveItem(item, offset) {
        if (content().dataset.type !== "Gym") {
            const siblings = directItems(item.parentElement);
            return PlannerInlineTiming.move("R", Number(content().dataset.routineId), itemKey(item), parentKey(item.parentElement), siblings.indexOf(item) + offset);
        }
        const siblings = directItems(item.parentElement), index = siblings.indexOf(item);
        [siblings[index], siblings[index + offset]] = [siblings[index + offset], siblings[index]];
        await apply({ action: "Reorder", parentContainerId: parentOf(item.parentElement), order: siblings.map(node => Number(node.dataset.itemId)) });
    }
    function beginReorder(parent) {
        if (content().dataset.type !== "Gym") { PlannerTiming.open("R", Number(content().dataset.routineId), parentKey(findList(parent))); return; }
        reorderParent = parent;
        const list = findList(parent);
        $("#reorder-title").textContent = `Reorder ${list.dataset.parentName}`;
        $("#reorder-list").replaceChildren();
        directItems(list).forEach(item => {
            const row = document.createElement("li"); row.dataset.id = item.dataset.itemId;
            const label = document.createElement("span"); label.textContent = `${item.dataset.kind}: ${item.dataset.text}`;
            row.append(label);
            [-1, 1].forEach(direction => {
                const button = document.createElement("button"); button.type = "button"; button.className = "icon-button";
                button.textContent = direction < 0 ? "↑" : "↓";
                button.dataset.direction = direction;
                button.setAttribute("aria-label", `Move ${item.dataset.text} ${direction < 0 ? "up" : "down"}`);
                button.addEventListener("click", () => {
                    if (direction < 0 && row.previousElementSibling) row.previousElementSibling.before(row);
                    else if (direction > 0 && row.nextElementSibling) row.nextElementSibling.after(row);
                    updateReorderButtons();
                    const focusButton = button.disabled ? row.querySelector("button:not(:disabled)") : button;
                    focusButton?.focus();
                });
                row.append(button);
            });
            $("#reorder-list").append(row);
        });
        updateReorderButtons();
        openDialog($("#reorder-dialog"));
    }
    function updateReorderButtons() {
        [...$("#reorder-list").children].forEach(row => {
            row.querySelector('[data-direction="-1"]').disabled = !row.previousElementSibling;
            row.querySelector('[data-direction="1"]').disabled = !row.nextElementSibling;
        });
    }
    $("#reorder-form").addEventListener("submit", async event => {
        event.preventDefault();
        if (await apply({ action: "Reorder", parentContainerId: reorderParent, order: [...$("#reorder-list").children].map(row => Number(row.dataset.id)) })) $("#reorder-dialog").close();
    });
    // Removing a placement is not always deleting its referenced routine. Owned containers lose
    // their descendants, while independent linked routines survive.
    function beginRemove(item) {
        $("#remove-title").textContent = "Remove item?";
        $("#confirm-remove").textContent = "Remove item";
        removeCommand = { action: "Remove", ...placement(item) };
        $("#remove-description").textContent = item.dataset.kind === "Container"
            ? `Remove “${item.dataset.text}” and every step and container inside it? Referenced routines will be kept.`
            : item.dataset.kind === "Routine" ? `Remove the link to “${item.dataset.text}”? The routine itself will be kept.` : `Remove “${item.dataset.text}”?`;
        openDialog($("#remove-dialog"));
    }
    // Deleting the routine definition is a separate confirmed command; SQL preserves workout logs
    // while clearing their routine association.
    function beginDeleteRoutine() {
        if(PlannerInlineTiming.dirty){showError("Save or cancel planned-time changes first.");return;}
        PlannerActions.retire("R",Number(content().dataset.routineId),content().dataset.version,null,content().querySelector("h1").textContent,
            ()=>{location.href="/Routines/Search";});
    }
    $("#confirm-remove").addEventListener("click", async () => { if (await apply(removeCommand)) $("#remove-dialog").close(); });
})();
