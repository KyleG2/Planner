// Measures wrapped content at physical print widths. Options rearrange the same saved snapshot;
// only Refresh preview reloads authenticated data. There are no planner mutations in this file.
(() => {
    "use strict";
    const dataElement=document.querySelector("#print-data");if(!dataElement)return;
    const data=JSON.parse(dataElement.textContent),model=PlannerPrintModel,$=s=>document.querySelector(s);
    const output=$("#print-pages"),measure=$("#print-measure"),button=$("#print-button");
    const completed=$("#print-completed"),guides=$("#print-guides"),duplex=$("#print-duplex");
    const size=$("#print-size"),notes=$("#print-notes"),copies=$("#print-copies"),separate=$("#print-separate");
    const timed=$("#print-timed"),whenever=$("#print-whenever"),hidePaths=$("#print-hidePaths");
    const snapshots=Array.isArray(data.snapshot)?data.snapshot:[data.snapshot];
    const checks=[["completed",completed],["timed",timed],["whenever",whenever],["hidePaths",hidePaths],["guides",guides],["duplex",duplex],["separate",separate]],values=[["size",size],["notes",notes],["copies",copies]];
    const sidebar=$("#print-options-panel"),placeholder=$("#print-placeholder"),refresh=$("#print-refresh");
    let generation=0,ready=false,selectionMatches=true;
    const segmenter=typeof Intl.Segmenter==="function"?new Intl.Segmenter("en",{granularity:"grapheme"}):null;
    const chars=text=>segmenter?Array.from(segmenter.segment(text),p=>p.segment):Array.from(text);
    const node=(tag,cls,text)=>{const n=document.createElement(tag);if(cls)n.className=cls;if(text!=null)n.textContent=text;return n;};
    const query=new URLSearchParams(location.search);
    for(const [name,input] of checks)if(input&&["true","false"].includes(query.get(name)))input.checked=query.get(name)==="true";
    for(const [name,input] of values)if(input&&query.has(name))input.value=query.get(name);
    const mobile=matchMedia("(max-width: 991px)");
    function discloseOptions() { sidebar.open=!mobile.matches; }
    mobile.addEventListener("change",discloseOptions);discloseOptions();

    // Scale the on-screen proof without moving the off-screen measurement or changing print size.
    function fitProof() {
        const style=getComputedStyle(output);
        const width=output.clientWidth-parseFloat(style.paddingLeft)-parseFloat(style.paddingRight);
        if(width>0) output.style.setProperty("--print-preview-zoom",String(Math.min(1,width/(210*96/25.4))));
    }
    new ResizeObserver(fitProof).observe(output);

    function writeOptions(params) {
        for(const [name,input] of checks)if(input)params.set(name,String(input.checked));
        for(const [name,input] of values)if(input)params.set(name,input.value);
    }
    document.querySelectorAll("#batch-form,#print-date-form").forEach(form=>{
        form.addEventListener("formdata",event=>writeOptions(event.formData));
    });
    const dateInput=$("#print-date"),dateUpdate=$("#print-date-update"),weekLink=$("#print-selection");
    function syncActions() {
        const printable=ready&&selectionMatches;
        document.body.classList.toggle("print-ready",printable);
        button.disabled=!printable;
        refresh.disabled=!selectionMatches||!snapshots.length;
        output.hidden=!selectionMatches||!snapshots.length;
        $("#print-status").hidden=!selectionMatches||!snapshots.length;
        placeholder.hidden=selectionMatches&&snapshots.length>0;
        placeholder.textContent=data.kind==="day"?"Select Update preview to show the new date."
            :"Choose your items, then select Update preview to see your cards.";
    }
    dateInput?.addEventListener("input",()=>{
        selectionMatches=dateInput.value===dateInput.defaultValue;
        dateUpdate.hidden=selectionMatches;
        syncActions();
    });
    document.addEventListener("planner:print-selection",event=>{
        selectionMatches=event.detail.matchesPreview;
        syncActions();
    });
    if(weekLink) {
        function updateWeekLink() {
            const url=new URL(weekLink.href);
            writeOptions(url.searchParams);
            weekLink.href=url.pathname+url.search;
        }
        for(const [,input] of checks)input?.addEventListener("change",updateWeekLink);
        updateWeekLink();
    }

    function page() {
        const sheet=node("section","print-sheet"),p=node("div","print-page"),body=node("div","print-page-body"),footer=node("footer","print-footer");
        p.append(body,footer);sheet.append(p);measure.append(sheet);return {sheet,p,body,footer};
    }
    const limit=p=>p.footer.getBoundingClientRect().top-4;
    function rowElement(row) {
        const el=node("div",row.compact?"print-row compact":"print-row");el.dataset.rowId=row.id;el.dataset.fragment=String(row.fragment);
        el.dataset.offset=String(row.offset);el.dataset.group=row.group||"";
        const check=node("span","print-check"+(row.fragment?" continued":""),row.fragment?"↪":row.checked?"✓":"");
        check.setAttribute("aria-label",row.fragment?"Continuation":row.checked?"Completed":"Not completed");
        const content=node("div","print-row-content");
        if(row.fragment)content.append(node("div","print-continuation","Continued"));
        content.append(node("div","print-row-text",row.text));
        if(row.meta)content.append(node("div","print-row-meta",row.meta));
        if(row.continues)content.append(node("div","print-continuation","Continues…"));
        el.append(check,content);return el;
    }
    function addRow(holder,row) {
        let heading;const previous=holder.querySelector(".print-row:last-of-type");
        if(!row.single&&row.group==="Completed"&&previous?.dataset.group!=="Completed") {heading=node("h3","print-card-group","Completed");holder.append(heading);}
        const el=rowElement(row);holder.append(el);return {el,remove(){el.remove();heading?.remove();}};
    }
    // Keep ordinary rows intact. Oversized items continue at grapheme boundaries with explicit
    // labels. Concatenating fragments in offset order recovers the original text exactly.
    function fill(queue,holder,bottom,allowSplit) {
        let count=0;
        while(queue.length) {
            const row=queue[0],candidate=addRow(holder,row);
            if(candidate.el.getBoundingClientRect().bottom<=bottom){queue.shift();count++;continue;}
            candidate.remove();if(count||!allowSplit)break;
            const text=chars(row.text);let lo=1,hi=text.length-1,best=0;
            while(lo<=hi) {
                const mid=Math.floor((lo+hi)/2),part=addRow(holder,{...row,text:text.slice(0,mid).join(""),continues:true});
                const fits=part.el.getBoundingClientRect().bottom<=bottom;part.remove();
                if(fits){best=mid;lo=mid+1;}else hi=mid-1;
            }
            if(!best)break;
            addRow(holder,{...row,text:text.slice(0,best).join(""),continues:true});
            queue[0]={...row,text:text.slice(best).join(""),offset:row.offset+best,fragment:row.fragment+1};count++;break;
        }
        return count;
    }
    // A section on its own reads down the left column and then down the right.
    // Measure at final width, then balance whole rows without changing reading order.
    function spreadSection(block,title,queue,bottom,allowSplit) {
        const section=node("section","print-section"),columns=node("div","print-day-columns");
        const left=node("div","print-rows"),right=node("div","print-rows");
        columns.append(left,right);section.append(node("h2","",title),columns);block.append(section);
        const count=fill(queue,left,bottom,allowSplit);
        if(!count){section.remove();return 0;}
        const extra=fill(queue,right,bottom,allowSplit);
        while(left.childElementCount>1) {
            const row=left.lastElementChild;
            if(right.getBoundingClientRect().bottom+row.getBoundingClientRect().height>
                left.getBoundingClientRect().bottom)break;
            right.prepend(row);
        }
        return count+extra;
    }
    function dayPages() {
        if(!timed.checked&&!whenever.checked&&!completed.checked)
            throw Error("Select at least one section to print.");
        const pages=[];let last,count=0;
        function next(){last=page();pages.push(last);if(pages.length>2000)throw Error("This printout is too large to prepare in one job.");}
        snapshots.forEach((snapshot,index)=>{
            const plan=model.day(snapshot,completed.checked,{timed:timed.checked,whenever:whenever.checked,hidePaths:hidePaths.checked}),queues=plan.sections.map(s=>s.rows.map(r=>({...r,id:index+"-"+r.id})));
            count+=queues.reduce((sum,q)=>sum+q.length,0);
            if(!last||separate?.checked)next();
            let continued=false,again=true;
            while(again) {
                const fresh=last.body.children.length===0,block=node("section","print-day-block");block.dataset.date=snapshot.date;
                block.append(node("h1","",plan.title+(continued?" - continued":"")));
                if(plan.context)block.append(node("p","print-context",plan.context));
                last.body.append(block);let progress=0;
                const active=[0,1,2].filter(i=>queues[i].length);
                if(active.length===1) {
                    const i=active[0];
                    progress=spreadSection(block,plan.sections[i].title,queues[i],limit(last),fresh);
                } else if(active.length) {
                    const columns=node("div","print-day-columns");block.append(columns);
                    for(const i of active.slice(0,2)) {
                        const section=node("section","print-section"),rows=node("div","print-rows");
                        section.append(node("h2","",plan.sections[i].title),rows);columns.append(section);
                        const filled=fill(queues[i],rows,limit(last),fresh);progress+=filled;if(!filled)section.remove();
                    }
                    if(active.length===3&&!queues[0].length&&!queues[1].length)
                        progress+=spreadSection(block,plan.sections[2].title,queues[2],limit(last),false);
                }
                if(!plan.sections.some(s=>s.rows.length)) {
                    const text=node("p","print-empty","No actions match these print options.");block.append(text);
                    if(text.getBoundingClientRect().bottom<=limit(last))progress=1;
                }
                if(!progress){block.remove();if(fresh)throw Error("An action or heading cannot fit at a readable size.");next();continue;}
                again=queues.some(q=>q.length);continued=true;if(again)next();
            }
        });
        pages.forEach((p,i)=>p.footer.append(node("span","","Planner"),node("span","","Page "+(i+1)+" of "+pages.length)));
        return {pages,count,days:snapshots.length};
    }
    function cardPages() {
        const preset=model.presets[size.value],copyCount=Number(copies.value),noteCount=Number(notes.value);
        if(!preset||!["0","3","6"].includes(notes.value)||!Number.isInteger(copyCount)||copyCount<1||copyCount>10)throw Error("Choose a supported size, notes option and 1–10 whole copies.");
        document.body.style.setProperty("--card-height",preset.height+"mm");document.body.style.setProperty("--card-rows",String(preset.slots/2));
        const cards=[],probe=page();let cutouts=0;
        const grid=node("div","print-card-grid");probe.body.append(grid);
        const bottom=card=>{const s=getComputedStyle(card);return card.getBoundingClientRect().bottom-parseFloat(s.paddingBottom)-parseFloat(s.borderBottomWidth)-1;};
        model.todoSets(snapshots,completed.checked).forEach((list,index)=>{
            for(let copy=1;copy<=copyCount;copy++) {
                let needsCounter=false;
                const queue=list.rows.map(r=>({...r,single:list.single,id:index+"-"+copy+"-"+r.id})),set=[];
                function create() {
                    const card=node("article","print-card"+(guides.checked?" guides":""));card.dataset.setKey=index+"-"+copy;
                    if(list.title) card.append(node("h2","",list.title));
                    if(list.context) card.append(node("p","print-card-context",list.context));
                    if(needsCounter) card.append(node("p","print-card-counter","Card 0000 of 0000"));
                    if(list.warning)card.append(node("p","print-card-warning",list.warning));
                    const rows=node("div","print-card-rows");card.append(rows);grid.append(card);return {card,rows};
                }
                // Measure without a counter first. Reflow only lists that need continuation cards.
                for (;;) {
                    do {
                        const {card,rows}=create();
                        if(queue.length){if(!fill(queue,rows,bottom(card),true))throw Error("A card cannot fit its title and content at a readable size. Choose a taller card.");}
                        else rows.append(node("p","print-empty","No items match these print options."));
                        if(rows.getBoundingClientRect().bottom>bottom(card))throw Error("The card heading is too long for this size. Choose a taller card.");
                        card.remove();set.push(card);if(cards.length+set.length>4000)throw Error("This selection is too large to prepare in one print job.");
                    } while(queue.length);
                    if(noteCount) {
                        const note=node("div","print-notes");note.append(node("h3","","Notes"));
                        for(let line=0;line<noteCount;line++)note.append(node("div","print-note-line"));
                        let card=set.at(-1);grid.append(card);card.append(note);
                        if(note.getBoundingClientRect().bottom>bottom(card)) {
                            note.remove();card.remove();const extra=create();card=extra.card;card.append(note);set.push(card);
                            if(note.getBoundingClientRect().bottom>bottom(card))throw Error("Notes and this title cannot fit at this size. Choose fewer lines or a taller card.");
                        }
                        card.remove();
                    }
                    if(needsCounter || set.length===1) break;
                    needsCounter=true;
                    set.length=0;
                    queue.push(...list.rows.map(r=>({...r,single:list.single,id:index+"-"+copy+"-"+r.id})));
                }
                if(set.length>1) set.forEach((c,i)=>c.querySelector(".print-card-counter").textContent="Card "+(i+1)+" of "+set.length);
                cutouts+=duplex.checked?Math.ceil(set.length/2):set.length;cards.push(...set);
            }
        });
        probe.sheet.remove();const paired=duplex.checked,packed=model.sheets(cards,paired,preset.slots),pages=[];
        packed.forEach((packedPage,i)=>{
            const p=page(),slots=node("div","print-card-grid");p.body.append(slots);
            packedPage.slots.forEach(card=>slots.append(card||node("div","print-card-placeholder")));
            if(packedPage.alignment)p.body.append(node("p","print-alignment","Alignment back — intentionally blank to keep the following duplex sheets paired correctly."));
            const label=packed.length===1?"":"Page "+(i+1)+" of "+packed.length+(paired?" · "+packedPage.face+" · sheet "+packedPage.sheet:"");
            p.footer.append(guides.checked&&i===0?node("span","scale-check","50 mm - check at 100% scale"):node("span","",""),node("span","",label));pages.push(p);
        });
        return {pages,cards:cards.length,paired,cutouts,height:preset.height,sets:snapshots.length*copyCount,sheets:packed.at(-1).sheet};
    }
    function previewSummary(result) {
        const count = (value, unit) => value + " " + unit + (value===1 ? "" : "s");
        const parts = [count(result.pages.length,"page")];
        if(result.cards) {
            parts.push(count(result.sheets,"sheet"), count(result.sets,"set"));
            if(result.paired) parts.push(count(result.cards,"content side"), count(result.cutouts,"cut-out card"));
            else parts.push(count(result.cards,"card"));
            parts.push("90 × "+result.height+" mm");
        } else {
            if(result.days>1) parts.unshift(count(result.days,"day"));
            parts.unshift(count(result.count,"action"));
            parts.push("A4 portrait");
        }
        return parts.join(" · ");
    }
    async function render() {
        const mine=++generation;ready=false;syncActions();
        $("#print-error").hidden=true;$("#print-status").textContent="Preparing saved content…";
        if($("#print-duplex-help"))$("#print-duplex-help").hidden=!duplex?.checked;
        try {
            if(!snapshots.length)return;
            await document.fonts.ready;if(mine!==generation)return;measure.replaceChildren();
            const result=data.kind==="day"?dayPages():cardPages();
            output.replaceChildren(...result.pages.map(p=>{
                const frame=node("div","print-sheet-frame");
                frame.append(p.sheet);
                return frame;
            }));
            measure.replaceChildren();
            ready=true;syncActions();fitProof();
            $("#print-status").textContent=previewSummary(result);
            if(data.kind==="day" && selectionMatches)window.PlannerDemoTour?.complete("print");
        } catch(error) {
            output.replaceChildren();measure.replaceChildren();$("#print-error").textContent=error.message;$("#print-error").hidden=false;$("#print-status").textContent="Print preview could not be prepared.";
        }
    }
    [...checks,...values].map(([,input])=>input).filter(Boolean).forEach(input=>input.addEventListener("change",render));copies?.addEventListener("input",render);
    button.onclick=()=>{if(ready&&selectionMatches)window.print();};
    refresh.onclick=()=>{
        if(!selectionMatches||!snapshots.length)return;
        const url=new URL(location.href);writeOptions(url.searchParams);location.replace(url.pathname+url.search);
    };
    document.addEventListener("keydown",event=>{if((event.ctrlKey||event.metaKey)&&event.key.toLowerCase()==="p"){event.preventDefault();if(ready&&selectionMatches)window.print();}});
    render();
})();
