// Owned-node timing drafts are independent of structural autosave and retain server conflict/version checks.
(() => {
 let active,serial=0;
 const nodes=n=>[n,...n.children.flatMap(nodes)];
 async function mount(kind,id,host,target){
  const mine=++serial;
  if(active?.dirty()){active.message("Save or cancel planned-time changes first.");return false;}
  active?.dispose();
  let view=await PlannerTiming.request("/Plans/Timing?kind="+kind+"&id="+id);
  if(mine!==serial||!host.isConnected)return false;
  let busy=false,blocked=false,controls=[],drafts=[];
  const cache="planner.inline."+kind+"."+id,status=document.createElement("p");
  status.className="inline-timing-status small";status.setAttribute("role","status");host.append(status);
  const dirty=()=>busy||drafts.some(d=>d.day.value!==d.originalDay||d.time.value!==d.originalTime);
  active={kind,id,blocked:()=>blocked,move:(key,parent,index)=>{if(dirty()){status.textContent="Save or cancel planned-time drafts before reordering.";return false;}return command({action:"Move",key,parent,index});},dirty,message:s=>status.textContent=s,dispose:()=>{controls.forEach(c=>c.remove());status.remove();}};
  function button(box,label,action,primary=false){
   const b=document.createElement("button");b.type="button";b.className="btn btn-sm "+(primary?"btn-primary":"btn-outline-secondary");b.textContent=label;b.onclick=action;box.append(b);return b;
  }
  function field(box,label,type,value){
   const l=document.createElement("label");l.textContent=label+" ";const input=document.createElement("input");input.type=type;input.value=value;input.className="form-control form-control-sm";l.append(input);box.append(l);return input;
  }
  function draw(){
   controls.forEach(c=>c.remove());controls=[];drafts=[];
   for(const node of nodes(view.root)){
    const owner=target(node.key,node);if(!owner)continue;
    const box=document.createElement("div");box.className="inline-plan-controls";box.dataset.inlineKey=node.key;
    if(node.readOnly){box.textContent="Referenced timing: "+PlannerTiming.format(node.start);owner.append(box);controls.push(box);continue;}
    const parent=nodes(view.root).find(p=>p.children.includes(node));
    if(view.root.type!=="Permanent list"){
     const day=field(box,"Day","number",Math.floor((node.start||0)/1440)+1);day.min=1;day.max=31;day.step=1;day.dataset.inlineDay="";
     const time=field(box,"Time","time",node.start==null?"":String(Math.floor(node.start%1440/60)).padStart(2,"0")+":"+String(node.start%60).padStart(2,"0"));time.dataset.inlineTime="";
     day.setAttribute("aria-label","Day for "+node.title);time.setAttribute("aria-label","Time for "+node.title);
     if(kind==="E"&&node.key==="root"){day.max=1;day.readOnly=true;}
     const draft={key:node.key,day,time,originalDay:day.value,originalTime:time.value};drafts.push(draft);
     const cancel=()=>{day.value=draft.originalDay;time.value=draft.originalTime;sessionStorage.removeItem(cache);};
     const save=()=>{if(!day.reportValidity()||!time.reportValidity())return;const p=time.value.split(":").map(Number);command({action:"SetTime",key:node.key,minutes:time.value?(Number(day.value)-1)*1440+p[0]*60+p[1]:null});};
     button(box,"Save time",save,true).dataset.inlineSave="";button(box,"Cancel",cancel).dataset.inlineCancel="";
     for(const input of[day,time])input.onkeydown=e=>{if(e.key==="Enter"){e.preventDefault();e.stopPropagation();save();}if(e.key==="Escape"){e.preventDefault();e.stopPropagation();cancel();}};
    }
    box.oninput=e=>e.stopPropagation();box.onchange=e=>e.stopPropagation();
    if(parent&&kind!=="E")for(const [label,offset]of[["Move up",-1],["Move down",1]]){
     const b=button(box,label,()=>{if(dirty()){status.textContent="Save or cancel time drafts before reordering.";return;}command({action:"Move",key:node.key,parent:parent.key,index:parent.children.indexOf(node)+offset});});
     b.disabled=offset<0?parent.children[0]===node:parent.children.at(-1)===node;
     b.setAttribute("aria-label",label+": "+node.title);
    }
    if(box.childNodes.length){owner.append(box);controls.push(box);}
   }
  }
  async function command(value){
   if(busy||blocked)return;
   sessionStorage.setItem(cache,JSON.stringify(value));
   const others=drafts.filter(d=>d.key!==value.key).map(d=>({key:d.key,day:d.day.value,time:d.time.value}));
   busy=true;status.textContent="Saving.";
   const disabled=controls.flatMap(c=>[...c.querySelectorAll("input,button")]).map(c=>[c,c.disabled]);disabled.forEach(([c])=>c.disabled=true);
   try{
    const result=await PlannerTiming.request("/Plans/Edit?kind="+kind+"&id="+id,{...value,sourceVersion:view.sourceVersion,version:view.version});
    if(result.saved){
     view=result.view;sessionStorage.removeItem(cache);draw();
     for(const saved of others){const d=drafts.find(d=>d.key===saved.key);if(d){d.day.value=saved.day;d.time.value=saved.time;}}
     status.textContent="All changes saved.";
     busy=false;document.dispatchEvent(new CustomEvent("planner:inline-timing-saved",{detail:view}));
    }else if(result.requiresShifts){
     const before=new Map(nodes(view.root).map(n=>[n.key,n.start]));
     const changes=nodes(result.view.root).filter(n=>!n.readOnly&&before.get(n.key)!==n.start);
     const html="<p>"+PlannerEntries.escape(result.message)+"</p><ul>"+changes.map(n=>"<li>"+PlannerEntries.escape(n.title)+": "+PlannerEntries.escape(PlannerTiming.format(before.get(n.key)))+" → "+PlannerEntries.escape(PlannerTiming.format(n.start))+"</li>").join("")+"</ul>";
     PlannerEntries.showDialog("Shift conflicting times?",html,PlannerEntries.cancel+PlannerEntries.save,()=>{PlannerEntries.close();command({...value,confirmShifts:true});},{local:true});
     status.textContent="Review the shifts. Cancelling retains your draft.";
    }else if(result.requiresTime){
     const node=nodes(view.root).find(n=>n.key===value.key),start=node.start??540;
     const html="<p>"+PlannerEntries.escape(result.message)+"</p><label>Day<input id='inline-new-day' class='form-control' type='number' min='1' max='31' value='"+(Math.floor(start/1440)+1)+"' required></label><label>Time<input id='inline-new-time' class='form-control' type='time' value='"+String(Math.floor(start%1440/60)).padStart(2,"0")+":"+String(start%60).padStart(2,"0")+"' required></label>";
     const prompt=PlannerEntries.showDialog("Choose a new start",html,PlannerEntries.cancel+PlannerEntries.save,()=>{
      const day=prompt.querySelector("#inline-new-day"),time=prompt.querySelector("#inline-new-time");
      if(!day.reportValidity()||!time.reportValidity())return;
      const parts=time.value.split(":").map(Number);PlannerEntries.close();
      command({...value,minutes:(Number(day.value)-1)*1440+parts[0]*60+parts[1]});
     },{local:true});
     PlannerEntries.guardDraft(prompt,()=>({day:prompt.querySelector("#inline-new-day").value,time:prompt.querySelector("#inline-new-time").value}),()=>PlannerEntries.close());
     status.textContent="Choose the moved item's new start, or cancel to keep the original order.";
    }else status.textContent=result.message||"Choose a time preserving the item order.";
   }catch(e){blocked=!e.status||e.status>=500||[401,409,423].includes(e.status);status.textContent=e.message+(blocked?" Reload before retrying; your attempted time is kept in this tab.":"");}
   finally{busy=false;disabled.forEach(([c,was])=>c.disabled=blocked||was);}
  }
  draw();let saved;try{saved=JSON.parse(sessionStorage.getItem(cache));}catch{}
  const restore=drafts.find(d=>d.key===saved?.key);
  if(restore&&saved.action==="SetTime"){restore.day.value=saved.minutes==null?"1":String(Math.floor(saved.minutes/1440)+1);restore.time.value=saved.minutes==null?"":String(Math.floor(saved.minutes%1440/60)).padStart(2,"0")+":"+String(saved.minutes%60).padStart(2,"0");status.textContent="Review the unconfirmed time. Nothing is submitted automatically.";}
  if(saved?.action==="Move")status.textContent="An order change for "+(nodes(view.root).find(n=>n.key===saved.key)?.title||"this item")+" was unconfirmed. Review the current order before retrying.";
  return true;
 }
 function unmount(){if(active?.dirty())return false;serial++;active?.dispose();active=null;return true;}
 window.PlannerInlineTiming={mount,unmount,move:(kind,id,key,parent,index)=>active?.kind===kind&&active?.id===id?active.move(key,parent,index):false,get mounted(){return !!active;},get blocked(){return !!active?.blocked();},get dirty(){return !!active?.dirty();}};
 addEventListener("beforeunload",e=>{if(active?.dirty()){e.preventDefault();e.returnValue="";}});
})();
