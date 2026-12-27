// Planner App/wwwroot/js/site.js
// Shared layout behaviour loaded before feature modules: account-change draft cleanup, connectivity
// notices, PlannerUi pagination and PlannerToast save notifications. Home-screen
// installation remains an online shortcut.

// Clear private drafts when the browser changes accounts, including after logout.
(() => {
    const owner = document.body.dataset.plannerOwner || "signed-out";
    if(owner==="signed-out"&&document.body.dataset.plannerReauth==="true")return;
    try {
    for (const storage of [sessionStorage, localStorage]) {
        if (storage.getItem("planner.owner") !== owner) {
            for (const key of Object.keys(storage)) if (key.startsWith("planner.")) storage.removeItem(key);
            storage.setItem("planner.owner", owner);
        }
    }
    } catch { /* Storage is optional; server ownership still applies. */ }
    window.addEventListener("storage", event => {
        if (event.key !== "planner.owner" || event.newValue === owner) return;
        if (document.body.dataset.plannerDemo === "true" && event.newValue)
            location.assign(event.newValue === "signed-out" ? "/Demo?ended=true" : "/Plans/Day");
        else location.reload();
    });
    // A page restored from browser back/forward cache must recheck its account.
    window.addEventListener("pageshow", event => { if (event.persisted) location.reload(); });
})();

// Installation is a shortcut to the live app. Never cache account pages or API
// responses in a service worker, and never imply an offline change was saved.
(() => {
    const banner = document.querySelector("#planner-connectivity");
    const update = () => { if (banner) banner.hidden = navigator.onLine; };
    addEventListener("online", update); addEventListener("offline", update); update();
})();

// Shared pagination for feature results.
window.PlannerUi = {
    // Keep explicit submission available. Supersede in-flight reads on the
    // keystroke, before the debounce interval, including during IME input.
    liveSearch(input,run,invalidate=()=>{}) {
        let timer;
        const cancel=()=>clearTimeout(timer);
        const schedule=event=>{
            cancel();invalidate();
            if(event.isComposing)return;
            timer=setTimeout(()=>{
                if(input.isConnected && !input.closest("dialog:not([open]),.modal:not(.show)") && input.form?.checkValidity()!==false)run();
            },275);
        };
        input.addEventListener("input",schedule);
        input.addEventListener("compositionend",schedule);
        input.form?.addEventListener("submit",cancel);
        return cancel;
    },
    pages(container, current, total, load) {
        container.replaceChildren();
        container.hidden = total <= 1;
        if (total <= 1) return;
        const list = document.createElement("ul"); list.className = "pagination justify-content-center flex-wrap";
        // Show a moving window of at most five page numbers, clamped near the first and last pages.
        const first = Math.max(1, Math.min(current - 2, total - 4)), last = Math.min(total, first + 4);
        const add = (label, page, disabled = false) => {
            const item = document.createElement("li"), button = document.createElement("button");
            item.className = `page-item${disabled ? " disabled" : ""}${page === current && typeof label === "number" ? " active" : ""}`;
            button.className = "page-link"; button.type = "button"; button.textContent = label; button.disabled = disabled;
            if (page === current && typeof label === "number") button.setAttribute("aria-current", "page");
            button.onclick = () => load(page); item.append(button); list.append(item);
        };
        add("Previous", current - 1, current === 1);
        for (let page = first; page <= last; page++) add(page, page);
        add("Next", current + 1, current === total); container.append(list);
    }
};
document.querySelector("[data-workout-kind]")?.addEventListener("change", event => { location.href = event.target.value; });

// One dismissible announcement across schedule controls; each save restarts its timer.
(() => {
    let timer, banner;
    window.PlannerToast = message => {
        clearTimeout(timer);
        banner?.remove();
        if (!message) return;
        banner = document.createElement("div");
        banner.className = "planner-toast alert alert-success";
        banner.setAttribute("role", "status");
        const text = document.createElement("span"); text.textContent = message;
        const close = document.createElement("button"); close.type = "button"; close.className = "btn-close"; close.setAttribute("aria-label", "Dismiss notification");
        close.onclick = () => { clearTimeout(timer); banner?.remove(); };
        banner.append(text, close); document.body.append(banner);
        timer = setTimeout(() => banner?.remove(), 5000);
    };
})();


// Expired sessions preserve the open editor. Reauthentication opens separately; requests are never replayed.
(() => {
    if(typeof window.fetch!=="function")return;
    const original=window.fetch.bind(window);
    window.fetch=async (...args)=>{
        const response=await original(...args);
        const requestUrl=new URL(args[0] instanceof Request?args[0].url:args[0],location.href);
        if(requestUrl.origin!==location.origin)return response;
        if(response.status===401 || response.redirected&&new URL(response.url).pathname.toLowerCase()==="/account/login"){
            if(document.body.dataset.plannerDemo==="true"){
                if(window.PlannerDemoSession){window.PlannerDemoSession.expire();return response;}
                if(!document.querySelector("#planner-demo-ended")){
                    const banner=document.createElement("div");banner.id="planner-demo-ended";banner.className="alert alert-warning";banner.setAttribute("role","alert");
                    banner.append("Your demo has ended. ");const link=document.createElement("a");link.href="/Demo?expired=true";link.textContent="Start a fresh demo";banner.append(link);
                    document.querySelector("main")?.prepend(banner);
                }
                return response;
            }
            if(!document.querySelector("#planner-sign-in")){
                const banner=document.createElement("div");banner.id="planner-sign-in";banner.className="alert alert-warning";banner.setAttribute("role","alert");
                banner.append("Your session has expired. Keep this tab open to retain your input. ");
                const link=document.createElement("a");link.textContent="Sign in again";link.href="/Account/Login?reauthenticate=true&returnUrl="+encodeURIComponent(location.pathname+location.search);link.target="_blank";link.rel="noopener";
                banner.append(link,document.createTextNode(", then return here and review before retrying. Nothing is resubmitted automatically."));
                document.querySelector("main")?.prepend(banner);
            }
            const data=await response.clone().json().catch(()=>({}));
            const headers=new Headers(response.headers);headers.set("Content-Type","application/json");headers.delete("Content-Length");headers.delete("Content-Encoding");
            return new Response(JSON.stringify({...data,detail:"Sign in again to continue. Your input remains in this tab; review before retrying."}),{status:401,headers});
        }
        return response;
    };
})();
