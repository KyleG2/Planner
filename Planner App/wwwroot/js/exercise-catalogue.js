// Planner App/wwwroot/js/exercise-catalogue.js
// Shared PlannerExerciseCatalogue helper for routine-editor.js and workouts.js. Resolves account-
// owned exercise IDs through MVC Workouts endpoints instead of renaming exercises already used by
// historical logs.

// Shared exercise selection for gym routines and workout logs.
window.PlannerExerciseCatalogue = (() => {
    let pending, dialog;
    window.addEventListener("beforeunload",event=>{
        if(dialog?.open && dialog._plannerDirty?.()) { event.preventDefault(); event.returnValue=""; }
    });
    // Share one pending options request across selectors. Drop the cache on failure and force a
    // reload after a newly created exercise.
    async function options(force = false) {
        if (!pending || force) pending = fetch("/Workouts/Options").then(async response => {
            const body = await response.json();
            if (!response.ok) throw new Error(body.detail || "Exercises could not be loaded.");
            return body;
        }).catch(error => { pending = null; throw error; });
        return pending;
    }
    // Preserve selection by stable exercise ID, with name matching only as a compatibility fallback
    // for a source prescription.
    function fill(select, exercises, id, name) {
        select.replaceChildren(new Option("Choose an exercise", ""));
        for (const exercise of exercises) select.add(new Option(exercise.name, String(exercise.id)));
        select.add(new Option("+ Create new exercise…", "new"));
        const chosen = id ? exercises.find(e => e.id === Number(id)) : exercises.find(e => e.name.toLowerCase() === (name || "").toLowerCase());
        select.value = chosen ? String(chosen.id) : "";
        select.dataset.previousValue = select.value;
    }
    // One reusable creation dialog resolves to the selected catalogue exercise, or null if the user
    // cancels.
    function create() {
        if (!dialog) {
            dialog = document.createElement("dialog"); dialog.className = "planner-dialog";
            dialog.setAttribute("aria-labelledby", "new-exercise-title");
            dialog.innerHTML = '<form><h2 id="new-exercise-title">Create an exercise</h2><label for="new-exercise-name" class="form-label">Exercise name</label><input id="new-exercise-name" class="form-control" maxlength="150" required autocomplete="off"><p class="text-muted small mt-2">This exercise will be available in gym routines and workout logs.</p><p class="dialog-error text-danger" role="alert"></p><div class="dialog-actions"><button type="button" class="btn btn-outline-secondary">Cancel</button><button type="submit" class="btn btn-primary">Create exercise</button></div></form>';
            document.body.append(dialog);
        }
        const form = dialog.querySelector("form"), name = dialog.querySelector("input"), error = dialog.querySelector(".dialog-error"), cancel = dialog.querySelector("button[type=button]");
        form.reset(); error.textContent = "";
        const recoveryKey="planner.exercise.name";
        try { name.value=sessionStorage.getItem(recoveryKey)||""; } catch {}
        if(name.value)error.textContent="Review this unconfirmed exercise name and check the catalogue before trying again. Nothing is submitted automatically.";
        return new Promise(resolve => {
            let busy = false, uncertain = false, result = null;
            dialog._plannerDirty=()=>busy||!!name.value;
            const close=()=>{
                if(busy)return;
                if(!name.value){dialog.close();return;}
                const prompt=PlannerEntries.confirm("Discard unsaved exercise?","Keep editing to finish this exercise, or discard the unsaved name.",
                    ()=>{PlannerEntries.close();if(!uncertain)sessionStorage.removeItem(recoveryKey);dialog.close();},"Discard changes",true,{local:true,onCancel:()=>PlannerEntries.close()});
                prompt.querySelector("[data-entry-close]").textContent="Keep editing";
            };
            cancel.onclick=close;
            dialog.oncancel=event=>{event.preventDefault();close();};
            dialog.onclick=event=>{
                const box=dialog.getBoundingClientRect();
                if(event.target===dialog&&(event.clientX<box.left||event.clientX>box.right||event.clientY<box.top||event.clientY>box.bottom))close();
            };
            dialog.onclose = () => resolve(result);
            form.onsubmit = async event => {
                event.preventDefault(); if (busy || uncertain || !name.value.trim()) return;
                sessionStorage.setItem(recoveryKey,name.value.trim());
                busy = true; form.querySelectorAll("button,input").forEach(e => e.disabled = true); error.textContent = "";
                let response,acknowledged=false;
                try {
                    response = await fetch("/Workouts/CreateExercise", { method: "POST", headers: { "Content-Type": "application/json", RequestVerificationToken: document.querySelector('input[name="__RequestVerificationToken"]').value }, body: JSON.stringify({ name: name.value.trim() }) });
                    const body = await response.json();
                    if (!response.ok) throw new Error(body.detail || "The exercise could not be created.");
                    acknowledged=true;
                    result = (await options(true)).exercises.find(e => e.id === body.id);
                    sessionStorage.removeItem(recoveryKey);dialog.close();
                } catch (exception) {
                    uncertain=!response||response.status>=500||acknowledged;
                    error.textContent = (exception.message || "The exercise could not be created.") + (uncertain?" Reload and check the catalogue before trying again; your name is kept in this tab.":" Correct the name and try again.");
                }
                finally { busy = false; form.querySelectorAll("button,input").forEach(e => e.disabled = false);if(uncertain)form.querySelector("[type=submit]").disabled=true; }
            };
            dialog.showModal(); name.focus();
        });
    }
    // The selector may disappear while an async dialog/request is open. Check that it is still
    // connected before updating its DOM or invoking the caller.
    async function wire(select, id, changed, name = null) {
        select.disabled = true;
        const catalogue = await options();
        if (!select.isConnected) return;
        fill(select, catalogue.exercises, id, name); select.disabled = false;
        select.onchange = async () => {
            if (!select.value && select.dataset.previousValue) { select.value = select.dataset.previousValue; return; }
            if (select.value === "new") {
                const exercise = await create();
                if (!select.isConnected) return;
                fill(select, (await options()).exercises, exercise?.id || select.dataset.previousValue);
                if (exercise) changed(exercise);
            } else {
                select.dataset.previousValue = select.value;
                const exercise = (await options()).exercises.find(e => String(e.id) === select.value);
                if (exercise) changed(exercise);
            }
        };
    }
    return { options, create, wire };
})();
