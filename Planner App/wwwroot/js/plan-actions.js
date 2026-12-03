// Shared deliberate scheduling, occurrence transfer and history-scope dialogs.
window.PlannerActions=(()=>{
 const ui=()=>PlannerEntries,esc=value=>ui().escape(value);
 function input(label,id,type,value,min,max){
  return '<label class="form-label mt-2" for="'+id+'">'+label+'</label><input class="form-control" id="'+id+'" type="'+type+'" value="'+esc(value||"")+'"'+(min?' min="'+min+'"':"")+(max?' max="'+max+'"':"")+'>';
 }
 function retire(kind,id,version,calendarVersion,title,after,noun=kind==="R"?"routine":"to-do",draft=null){
  const parent=ui().captureDialog(),close=()=>parent?parent.restore():ui().close();
  const d=ui().showDialog("Retire "+noun+"?",'<p><strong>'+esc(title)+'</strong></p><p>Remove all current and future dates and reminder links for this '+esc(noun)+'. '+
    (kind==="R"?'Incoming routine links are removed. Logged workouts and measurements are kept and unlinked. ':'')+
    'Choose what happens to its captured appearances.</p>'+(draft?'<p>This also discards the open editing draft.</p>':'')+
    '<label for="history-scope">Past appearances</label><select id="history-scope" class="form-select"><option value="keep">Keep captured history</option><option value="remove">Delete captured appearances too</option></select>',
    ui().cancel+'<button class="btn btn-danger" type="submit">Retire and keep history</button>',()=>
    ui().write("/Plans/Retire",{kind,id,version,calendarVersion,removeHistory:d.querySelector("select").value==="remove",
     ...(draft?{draftId:draft.id,draftVersion:draft.version}:{})},async()=>{ui().close();await after();}),{onCancel:close});
  if(noun!=="appointment / event") (draft?Promise.resolve(draft.assignment):ui().request("/Plans/Assignment?"+new URLSearchParams({kind,id}))).then(snapshot=>{
   if(!d.open || !d.querySelector("#history-scope"))return;
   const dates=(snapshot.schedule.dates||[]).filter(date=>date.isIncluded);
   const details=document.createElement("p");
   details.textContent=dates.length?dates.length+" selected date"+(dates.length===1?"":"s")+": "+dates.slice(0,5).map(link=>ui().date(link.date)).join(", ")+(dates.length>5?" …":"")+".":"No individually selected future dates.";
   if(snapshot.schedule.repeat)details.append(" The repeating schedule will also end.");
   d.querySelector('label[for="history-scope"]').before(details);
  }).catch(()=>{});
  d.querySelector("select").onchange=()=>{d.querySelector("[type=submit]").textContent=d.querySelector("select").value==="remove"?"Delete "+noun+" everywhere":"Retire and keep history";};
  ui().guardDraft(d,()=>d.querySelector("select").value,close);
 }
 async function listDate(view,date,after){return PlannerSchedule.open("E",view.entry.id,{date,after});}
 function inlineTitle(heading,kind,id,version,after){
  if(!heading || heading.querySelector("input"))return;
  const original=heading.textContent,input=document.createElement("input");
  input.className="form-control";input.required=true;input.maxLength=150;input.value=original;input.setAttribute("aria-label","Title");
  const message=document.createElement("small");message.className="d-block text-danger";message.setAttribute("role","alert");
  let saving=false,finished=false;
  function close(title){finished=true;heading.textContent=title;message.remove();}
  async function commit(){
   if(saving||finished)return;
   const title=input.value.trim();
   if(!title){message.textContent="Enter a title.";return;}
   if(title===original){close(original);return;}
   saving=true;input.readOnly=true;
   try{await ui().request("/Plans/Rename",{kind,id,version,title});close(title);await after();}
   catch(e){message.textContent=e.message;input.readOnly=false;}
   finally{saving=false;}
  }
  input.onblur=commit;input.onkeydown=e=>{
   if(e.isComposing)return;
   if(e.key==="Enter"){e.preventDefault();commit();}
   if(e.key==="Escape"&&!saving){e.preventDefault();close(original);heading.focus();}
  };
  heading.replaceChildren(input);heading.after(message);input.focus();input.select();
 }
 function transfer(view,target,after){
  const parent=ui().captureDialog(),e=view.entry,cache="planner.appointment.transfer."+e.id;
  let recovered;try{recovered=JSON.parse(sessionStorage.getItem(cache));}catch{}
  const token=recovered?.body?.token||crypto.randomUUID(),source=recovered?.body?.sourceDate||view.occurrenceDate||e.date||view.context.today;
  const persist=async(body,afterSave)=>{sessionStorage.setItem(cache,JSON.stringify({title:e.title,body}));return ui().write("/Plans/Transfer",body,async()=>{sessionStorage.removeItem(cache);await afterSave();});};
  const d=ui().showDialog("Move or copy appointment",'<p><strong>'+esc(e.title)+'</strong></p><label for="appointment-mode" class="form-label">What would you like to do?</label><select id="appointment-mode" class="form-select" required><option value="">Choose Move or Copy</option><option value="Copy">Copy to another day</option><option value="Move">Move this occurrence</option></select>'+
   input("Original occurrence","appointment-source","date",source,"1900-01-01",view.context.maxDate)+input("Destination","appointment-destination","date",target||view.context.today,view.context.today,view.context.maxDate)+
   (e.isAllDay?'<p class="mt-3">All-day appointment; no clock times.</p>':input("Start time","appointment-start","time",e.time)+input("End time (earlier means next day)","appointment-end","time",e.endTime))+
   '<p class="small mt-3">Copy leaves the original and starts with no attendance recorded. Move affects only this occurrence. Past appearances can be copied; historical records are retained.</p>',
   ui().cancel+ui().save,()=>persist({id:e.id,sourceDate:d.querySelector("#appointment-source").value,date:d.querySelector("#appointment-destination").value,mode:d.querySelector("#appointment-mode").value,
    version:recovered?.body?.version||e.version,calendarVersion:recovered?.body?.calendarVersion||view.context.calendarVersion,token,time:d.querySelector("#appointment-start")?.value||null,endTime:d.querySelector("#appointment-end")?.value||null},async()=>{ui().close();await after();}),
   {onCancel:()=>parent?parent.restore():ui().close()});
  const times=()=>{if(e.isAllDay)return;const date=d.querySelector("#appointment-source").value,weekday=(new Date(date+"T12:00:00Z").getUTCDay()+6)%7,day=e.times.find(t=>t.weekday===weekday);
   d.querySelector("#appointment-start").value=e.sameTimeEveryDay?e.time||"":day?.start||"";d.querySelector("#appointment-end").value=e.sameTimeEveryDay?e.endTime||"":day?.end||"";};
  d.querySelector("#appointment-source").onchange=times;times();
  if(recovered?.body){
   d.querySelector("#appointment-mode").value=recovered.body.mode;d.querySelector("#appointment-destination").value=recovered.body.date;
   if(!e.isAllDay){d.querySelector("#appointment-start").value=recovered.body.time||"";d.querySelector("#appointment-end").value=recovered.body.endTime||"";}
  }
  if(!e.isAllDay){d.querySelector("#appointment-start").required=true;d.querySelector("#appointment-end").required=true;}
  d.querySelector("#appointment-source").required=true;d.querySelector("#appointment-destination").required=true;
  ui().guardDraft(d,()=>({mode:d.querySelector("#appointment-mode").value,date:d.querySelector("#appointment-destination").value,source:d.querySelector("#appointment-source").value,start:d.querySelector("#appointment-start")?.value,end:d.querySelector("#appointment-end")?.value}),()=>parent?parent.restore():ui().close());
 }
 document.addEventListener("DOMContentLoaded",()=>{
  if(typeof PlannerEntries==="undefined")return;
  for(const key of Object.keys(sessionStorage).filter(k=>k.startsWith("planner.appointment.transfer."))){
   let saved;try{saved=JSON.parse(sessionStorage.getItem(key));}catch{}if(!saved?.body)continue;
   const panel=document.createElement("div");panel.className="alert alert-warning";panel.setAttribute("role","status");
   panel.append("An unconfirmed appointment change is kept in this tab. ");
   const review=document.createElement("button");review.type="button";review.className="btn btn-sm btn-outline-primary";review.textContent="Review appointment change";
   review.onclick=()=>{
    const text="<p>"+esc(saved.title)+"</p><p>"+esc(saved.body.mode)+": "+esc(saved.body.sourceDate)+" → "+esc(saved.body.date)+" "+esc(saved.body.time||"All day")+" "+esc(saved.body.endTime||"")+"</p><p>Check the calendar before retrying. The same request identity will be used; nothing is submitted automatically.</p>";
    const dialog=ui().showDialog("Review unconfirmed appointment change",text,ui().cancel+'<button type="button" class="btn btn-danger" id="discard-transfer-copy">Discard changes</button><button type="submit" class="btn btn-primary">Check/retry this exact change</button>',
     ()=>ui().write("/Plans/Transfer",saved.body,()=>{sessionStorage.removeItem(key);panel.remove();ui().close();window.PlannerToast?.("Appointment change confirmed. Reload the calendar to review it.");}),{local:true});
    dialog.querySelector("#discard-transfer-copy").onclick=()=>{sessionStorage.removeItem(key);panel.remove();ui().close();};
   };
   panel.append(review);document.querySelector("main")?.prepend(panel);
  }
 });
 return {retire,listDate,transfer,inlineTitle};
})();
