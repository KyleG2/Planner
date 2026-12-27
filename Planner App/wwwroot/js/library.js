// Remember only position and batch count. Always reload private content as the signed-in owner.
function PlannerLibrary(grid, status, footer, result, fetchPage) {
    const key = "planner.library." + document.body.dataset.plannerOwner + location.pathname + location.search;
    let page = result.pageNumber, disposed = false;
    const button = document.createElement("button");
    button.type = "button";
    button.className = "btn btn-outline-primary";
    button.textContent = "Load more";
    footer.classList.add("text-center","mt-3");
    footer.replaceChildren(button);
    function update() {
        status.textContent = "Showing " + grid.querySelectorAll(".routine-card").length + " of " + result.totalCount;
        footer.hidden = page >= result.totalPages;
    }
    async function more() {
        if (disposed || button.disabled || page >= result.totalPages) return false;
        button.disabled = true;
        try {
            const markup = await fetchPage(page + 1);
            if (disposed) return false;
            grid.insertAdjacentHTML("beforeend", markup);
            page++;
            update();
            return true;
        } catch {
            if (!disposed) status.textContent = "Unable to load more results. Please try again.";
            return false;
        } finally { button.disabled = false; }
    }
    function remember() {
        try { sessionStorage.setItem(key, JSON.stringify({page, scroll:window.scrollY})); } catch {}
    }
    button.onclick = () => more();
    grid.addEventListener("click", remember);
    update();
    async function restore() {
        let state;
        try {
            state = JSON.parse(sessionStorage.getItem(key));
            sessionStorage.removeItem(key);
        } catch { return; }
        if (!state) return;
        while (page < state.page && await more()) {}
        if (!disposed) window.scrollTo({top:state.scroll,behavior:"instant"});
    }
    restore();
    return {dispose() {
        disposed = true;
        grid.removeEventListener("click",remember);
        try { sessionStorage.removeItem(key); } catch {}
    }};
}

(() => {
    const panel=document.querySelector("#routine-results");
    const form=document.querySelector("#search-filters form");
    if(!panel||!form)return;
    let library,active;
    async function results(url,signal){
        const response=await fetch(url,{signal});
        if(!response.ok||response.redirected)throw Error("Search failed");
        const page=new DOMParser().parseFromString(await response.text(),"text/html");
        const next=page.querySelector("#routine-results");
        if(!next||page.body.dataset.plannerOwner!==document.body.dataset.plannerOwner)throw Error("Reload to continue");
        return next;
    }
    function attach(){
        const grid=panel.querySelector(".library-grid[data-pages]");
        if(!grid)return;
        const result={pageNumber:Number(grid.dataset.page),totalPages:Number(grid.dataset.pages),totalCount:Number(grid.dataset.total)};
        library=PlannerLibrary(grid,panel.querySelector("#library-count"),panel.querySelector("#library-more"),result,async page=>{
            const url=new URL(location.href);
            url.searchParams.set("page",page);
            const next=(await results(url)).querySelector(".library-grid");
            if(Number(next?.dataset.page)!==page)throw Error("Results changed");
            return next.innerHTML;
        });
    }
    function stop(){active?.abort();panel.removeAttribute("aria-busy");}
    async function search(){
        stop();
        const request=active=new AbortController();
        const url=new URL(form.action);
        url.search=new URLSearchParams(new FormData(form)).toString();
        panel.setAttribute("aria-busy","true");
        try{
            const next=await results(url,request.signal);
            if(request.signal.aborted)return;
            library?.dispose();
            history.replaceState(null,"",url);
            panel.replaceChildren(...next.childNodes);
            attach();
        }catch{
            if(!request.signal.aborted){
                library?.dispose();
                panel.textContent="Could not load routines. Try Search again or reload the page.";
            }
        }finally{if(request===active)panel.removeAttribute("aria-busy");}
    }
    const cancel=PlannerUi.liveSearch(form.elements.Name,search,stop);
    form.elements.TypeCode.onchange=()=>{cancel();search();};
    form.onsubmit=event=>{event.preventDefault();search();};
    attach();
})();
