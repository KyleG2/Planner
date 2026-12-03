// Keep the stored precision separate from the increment used by the controls.
(() => {
    const selector = "input[data-weight],input[data-shared-weight],#exercise-weight,input[id^='draft-weight-'],#cardio-distance";
    let stopHold = () => {};
    function step(input, direction) {
        if (!input.isConnected || input.disabled || input.readOnly || !input.checkValidity()) return false;
        const scale = Math.round(1 / Number(input.step));
        const before = Number(input.value || 0);
        const value = Math.min(Number(input.max), Math.max(Number(input.min),
            (Math.round(before * scale) + direction * scale / 10) / scale));
        if (value === before) return false;
        input.value = String(value);
        input.dispatchEvent(new Event("input", {bubbles:true}));
        return true;
    }
    function bind(input, button, direction) {
        let ignoreClick = false;
        button.addEventListener("pointerdown", event => {
            if (event.button !== 0 || !event.isPrimary) return;
            stopHold();
            button.focus();
            button.setPointerCapture(event.pointerId);
            ignoreClick = true;
            let timer;
            const stop = () => clearTimeout(timer);
            stopHold = stop;
            const repeat = () => { if (step(input,direction)) timer = setTimeout(repeat,80); };
            if (step(input,direction)) timer = setTimeout(repeat,350);
        });
        for (const name of ["pointerup","pointercancel","lostpointercapture","blur"]) button.addEventListener(name,() => stopHold());
        button.addEventListener("click",event => {
            if (!ignoreClick || event.detail === 0) step(input,direction);
            ignoreClick = false;
        });
    }
    function mount(input) {
        if (input.dataset.decimalReady) return;
        input.dataset.decimalReady = "true";
        if (input.id === "cardio-distance") {
            input.parentElement.querySelectorAll("[data-distance-step]").forEach(button => bind(input,button,Number(button.dataset.distanceStep)));
        } else {
            const wrap = document.createElement("span");
            wrap.className = "decimal-stepper";
            input.before(wrap); wrap.append(input);
            for (const direction of [-1,1]) {
                const button = document.createElement("button");
                button.type = "button"; button.className = "btn btn-outline-secondary btn-sm";
                button.textContent = direction < 0 ? "−" : "+";
                button.setAttribute("aria-label",(direction < 0 ? "Decrease" : "Increase") + " weight by 0.1 kg");
                if (direction < 0) input.before(button); else input.after(button);
                bind(input,button,direction);
            }
        }
        input.addEventListener("keydown",event => {
            if (!["ArrowUp","ArrowDown"].includes(event.key)) return;
            event.preventDefault(); step(input,event.key === "ArrowUp" ? 1 : -1);
        });
    }
    function scan(node) {
        if (node.nodeType !== 1) return;
        if (node.matches(selector)) mount(node);
        node.querySelectorAll(selector).forEach(mount);
    }
    scan(document.body);
    new MutationObserver(records => records.forEach(record => record.addedNodes.forEach(scan)))
        .observe(document.body,{childList:true,subtree:true});
    window.addEventListener("blur",() => stopHold());
    document.addEventListener("visibilitychange",() => { if (document.hidden) stopHold(); });
})();
