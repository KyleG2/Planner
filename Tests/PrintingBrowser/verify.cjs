// Dependency-free Chrome/Edge checks of actual MVC-rendered print views. All user data is synthetic.
// Usage: node verify.cjs <fixture-output-directory> <chrome-or-edge-executable>
const {spawn}=require('node:child_process'),fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const dir=path.resolve(process.argv[2]),exe=process.argv[3],web=path.resolve(__dirname,'../../Planner App/wwwroot');
const model=require(path.join(web,'js/planner-print-model.js')),base='https://print.fixture';
const browserProcess=spawn(exe,['--headless=new','--no-sandbox','--disable-gpu','--disable-background-networking','--no-first-run','--remote-debugging-pipe','--user-data-dir='+path.join(dir,path.basename(exe)+'-profile'),'about:blank'],{windowsHide:true,stdio:['ignore','ignore','pipe','pipe','pipe']});
let serial=0,buffer='',session,printData,batchPicks=[],readFailures=false;
let observeTour=false, demoPrint=false;
const pending=new Map(),requests=[],errors=[];
let browserError='';browserProcess.stderr.on('data',chunk=>{browserError=(browserError+chunk).slice(-2000);});
browserProcess.on('error',error=>{for(const [,reject] of pending.values())reject(error);pending.clear();});
browserProcess.on('exit',code=>{for(const [,reject] of pending.values())reject(Error('Browser exited '+code+': '+browserError));pending.clear();});
function command(method,params={},sessionId){const id=++serial;return new Promise((resolve,reject)=>{const timer=setTimeout(()=>{pending.delete(id);reject(Error('Browser did not respond to '+method+': '+browserError));},15000);pending.set(id,[value=>{clearTimeout(timer);resolve(value);},error=>{clearTimeout(timer);reject(error);}]);browserProcess.stdio[3].write(JSON.stringify({id,method,params,sessionId})+'\0');});}
const send=(event,status,body,type)=>command('Fetch.fulfillRequest',{requestId:event.requestId,responseCode:status,responseHeaders:[{name:'Content-Type',value:type},{name:'Cache-Control',value:'no-store'}],body:Buffer.from(body).toString('base64')},session);
const source=(title,items,type='R')=>({entry:{id:1,type,title},occurrenceDate:'2026-11-24',isTemplate:false,isArchived:false,items});
const item=(i)=>({text:'ITEM '+i+' — café 星 👨‍👩‍👦 '+('detail '.repeat(i%4+1)),isChecked:i%7===0,position:i});
const lists=[source('Shopping',Array.from({length:31},(_,i)=>item(i))),source('Travel',Array.from({length:7},(_,i)=>item(i+100))),source('Empty selection',[])];
lists.forEach((list,index)=>{list.entry.id=index+1;});
function selection(id,date,template) {
 const view=structuredClone(lists[id-1]);
 view.isTemplate=template;
 view.occurrenceDate=template?null:date||'2026-11-24';
 return view;
}
function replaceData(html,id,data) {
 return html.replace(new RegExp('(<script id="'+id+'" type="application/json">)[\\s\\S]*?(</script>)'),(_,a,b)=>a+JSON.stringify(data).replace(/</g,'\\u003c')+b);
}
async function serve(event){
 const url=new URL(event.request.url);requests.push({path:url.pathname,method:event.request.method});
 if(url.origin!==base)return command('Fetch.failRequest',{requestId:event.requestId,errorReason:'BlockedByClient'},session);
 if(url.pathname.startsWith('/Entries/Data/')){
  const id=Number(url.pathname.split('/').at(-1));if(readFailures&&id===3)return send(event,404,JSON.stringify({detail:'Selected list unavailable'}),'application/json');
  const view=selection(id,url.searchParams.get('date'),url.searchParams.get('template')==='true');
  return send(event,200,JSON.stringify(view),'application/json');
 }
 if(url.pathname==='/Entries/Search')return send(event,200,JSON.stringify({totalCount:3,pageNumber:1,totalPages:1,items:lists.map((v,i)=>({id:i+1,title:v.entry.title,type:'R',date:v.occurrenceDate}))}),'application/json');
 const names={'/day':'day','/todo':'todo','/lists':'lists','/week':'week','/batch-todo':'batch-todo','/batch-day':'batch-day'};
 if(url.pathname==='/Print/Batch') names[url.pathname]='batch-day';
 if(url.pathname==='/Print/Day') names[url.pathname]='day';
 if(url.pathname==='/Print/Prepare') names[url.pathname]=url.searchParams.get('kind')==='day'?'week':'lists';
 let name=names[url.pathname];
 if(name){
  if(demoPrint && name==='day')name='demo-day';
  let html=fs.readFileSync(path.join(dir,name+'.html'),'utf8');
  if(observeTour)html=html.replace(/(<script src="\/js\/site\.js[^\"]*"><\/script>)/,'$1<script>window.tourEvents=[];window.PlannerDemoTour={complete:x=>window.tourEvents.push(x)};</script>');
  if(name.startsWith('batch')) {
   html=replaceData(html,'batch-data',{kind:name==='batch-day'?'day':'todo',picks:batchPicks});
   if(name==='batch-day'&&url.searchParams.get('completed')==='false') html=html.replace(/(<input id="batch-completed"[^>]+) checked="checked"/,'$1');
  } else {
   let data=printData;
   if(url.pathname==='/Print/Day') {
    const date=url.searchParams.get('date');
    data={...printData,snapshot:{...printData.snapshot,date}};
    html=html.replace('name="date" value="2026-11-24"','name="date" value="'+date+'"');
   }
   if(url.pathname==='/Print/Prepare'&&name==='lists') {
    const picks=url.searchParams.getAll('pick');
    const snapshot=picks.map(pick=>{const [id,date,template]=pick.split('|');return selection(Number(id),date,template==='true');});
    data={kind:'todo',snapshot,backUrl:url.searchParams.get('returnUrl')};
   }
   html=replaceData(html,'print-data',data);
  }
  return send(event,200,html,'text/html');
 }
 const file=path.join(web,url.pathname);if(fs.existsSync(file)&&fs.statSync(file).isFile())return send(event,200,fs.readFileSync(file),file.endsWith('.css')?'text/css':file.endsWith('.svg')?'image/svg+xml':'application/javascript');
 return send(event,404,'','text/plain');
}
browserProcess.stdio[4].on('data',chunk=>{buffer+=chunk;let end;while((end=buffer.indexOf('\0'))>=0){const message=JSON.parse(buffer.slice(0,end));buffer=buffer.slice(end+1);if(message.id&&pending.has(message.id)){const [yes,no]=pending.get(message.id);pending.delete(message.id);message.error?no(Error(message.error.message)):yes(message.result);}else if(message.method==='Fetch.requestPaused')serve(message.params).catch(e=>errors.push(e.message));else if(message.method==='Runtime.exceptionThrown')errors.push(message.params.exceptionDetails.exception?.description||message.params.exceptionDetails.text);}});
const cdp=(method,params)=>command(method,params,session);
async function js(expression){const value=await cdp('Runtime.evaluate',{expression,awaitPromise:true,returnByValue:true,userGesture:true});if(value.exceptionDetails)throw Error(value.exceptionDetails.exception?.description||value.exceptionDetails.text);return value.result.value;}
async function until(expression){for(let i=0;i<180;i++){try{if(await js(expression))return;}catch{}await new Promise(r=>setTimeout(r,30));}throw Error('Timed out: '+expression+' '+await js('document.body.innerText.slice(0,400)'));}
async function visit(route,ready='document.body.classList.contains("print-ready")||document.querySelector("#print-error")?.hidden===false'){await js('window.fixtureNavigating=true');await cdp('Page.navigate',{url:base+route});await until('!window.fixtureNavigating&&('+ready+')');}
async function preview(route){await visit(route);assert.equal(await js('document.querySelector("#print-error").hidden'),true,await js('document.querySelector("#print-error").textContent'));}
async function change(selector,value){await js(`(()=>{const e=document.querySelector(${JSON.stringify(selector)});e.value=${JSON.stringify(value)};e.dispatchEvent(new Event('change',{bubbles:true}));})()`);await until('document.body.classList.contains("print-ready")||!document.querySelector("#print-error").hidden');}
async function accountRows(expected){
 const rows=await js('[...document.querySelectorAll("#print-pages .print-row")].map(r=>({id:r.dataset.rowId,fragment:Number(r.dataset.fragment),text:r.querySelector(".print-row-text").textContent}))');
 assert.equal(new Set(rows.map(r=>r.id)).size,expected.length);
 for(const expectedRow of expected){const fragments=rows.filter(r=>r.id===expectedRow.id).sort((a,b)=>a.fragment-b.fragment);assert.ok(fragments.length,'Missing '+expectedRow.id);assert.equal(fragments.map(r=>r.text).join(''),expectedRow.text);}
 assert.equal(await js(`[...document.querySelectorAll('#print-pages .print-row,#print-pages .print-notes')].every(r=>{const card=r.closest('.print-card'),sheet=r.closest('.print-sheet');const scale=sheet.getBoundingClientRect().width/(210*96/25.4);const max=card?card.getBoundingClientRect().bottom-(parseFloat(getComputedStyle(card).paddingBottom)+.5)*scale:r.closest('.print-page').querySelector('.print-footer').getBoundingClientRect().top-3*scale;return r.getBoundingClientRect().bottom<=max;})`),true,'Clipped content');
}
async function pdf(name){
 const expected=await js('document.querySelectorAll("#print-pages .print-sheet").length');await cdp('Emulation.setEmulatedMedia',{media:'print'});
 assert.equal(await js('getComputedStyle(document.querySelector(".print-controls")).display'),'none');
 assert.equal(await js('getComputedStyle(document.querySelector(".planner-navbar").closest("header")).display'),'none');
 assert.ok(Math.abs(await js('document.querySelector("#print-pages .print-sheet").getBoundingClientRect().width')*25.4/96-190)<.1,'Print media restores unscaled page width');
 const result=await cdp('Page.printToPDF',{printBackground:false,preferCSSPageSize:true,displayHeaderFooter:false});
 const bytes=Buffer.from(result.data,'base64'),actual=(bytes.toString('latin1').match(/\/Type\s*\/Page\b/g)||[]).length;assert.equal(actual,expected,'Unexpected PDF pages');
 fs.writeFileSync(path.join(dir,path.basename(exe)+'-'+name+'.pdf'),bytes);await cdp('Emulation.setEmulatedMedia',{media:''});console.log('PDF '+name+': '+actual+' pages');
}
async function run(){
 const {targetId}=await command('Target.createTarget',{url:'about:blank'});session=(await command('Target.attachToTarget',{targetId,flatten:true})).sessionId;
 await cdp('Page.enable');await cdp('Runtime.enable');await cdp('Network.enable');await cdp('Fetch.enable',{patterns:[{urlPattern:'*'}]});
 await cdp('Emulation.setDeviceMetricsOverride',{width:1440,height:1000,deviceScaleFactor:1,mobile:false});
 printData={kind:'todo',snapshot:lists,backUrl:'/Todos/Search'};
 let combinations=0;
 for(const size of ['small','standard','tall'])for(const notes of [0,3,6])for(const duplex of [false,true])for(const copies of [1,2]){
  await preview(`/lists?size=${size}&notes=${notes}&duplex=${duplex}&copies=${copies}`);
  const expected=lists.flatMap((view,index)=>Array.from({length:copies},(_,copy)=>model.todo(view,false).rows.map(r=>({...r,id:index+'-'+(copy+1)+'-'+r.id}))).flat());await accountRows(expected);
  const geometry=await js(`[...document.querySelectorAll('.print-card')].map(card=>{const r=card.getBoundingClientRect(),p=card.closest('.print-page').getBoundingClientRect();return {set:card.dataset.setKey,number:Number(card.querySelector('.print-card-counter')?.textContent.match(/Card ([0-9]+)/)?.[1] || 1),x:r.left-p.left,y:r.top-p.top,w:r.width,h:r.height,pw:p.width,page:[...document.querySelectorAll('.print-sheet')].indexOf(card.closest('.print-sheet'))};})`);
  for(const card of geometry){assert.ok(Math.abs(card.w*25.4/96-90)<.1);assert.ok(Math.abs(card.h*25.4/96-model.presets[size].height)<.1);
   if(duplex&&card.number%2===1){const back=geometry.find(b=>b.set===card.set&&b.number===card.number+1);if(back){assert.equal(back.page,card.page+1);assert.ok(Math.abs(card.x+back.x+card.w-card.pw)<.2);assert.ok(Math.abs(card.y-back.y)<.2);}}
  }
  assert.equal(await js('document.querySelectorAll(".print-notes").length'),notes?lists.length*copies:0);
  if(notes===6&&duplex&&copies===2)await pdf(size+'-batch');combinations++;
 }
 console.log('PASS '+combinations+' size/notes/duplex/copy combinations with complete text accounting and mirrored placement');
 const tasks=[source("Walk",[],"S"),source("Sing",[],"T"),source("Read",[],"S")];
 tasks.forEach((task,i)=>task.entry.id=10+i);
 tasks[2].occurrenceDate="2026-11-25";
 printData={kind:'todo',snapshot:[tasks[0],lists[1],...tasks.slice(1)]};
 await preview('/lists?size=standard&notes=0&duplex=false&copies=2&completed=true');
 const groups=await js('[...document.querySelectorAll(".print-card")].filter(c=>c.querySelector("h2")?.textContent==="Single to-dos").map(c=>[...c.querySelectorAll(".print-row-text")].map(r=>r.textContent))');
 assert.deepEqual(groups,[["Walk","Sing","Read"],["Walk","Sing","Read"]]);
 await pdf('grouped-single-todos');
 const huge=source('Long Unicode list '+('title '.repeat(8)),Array.from({length:200},(_,i)=>item(i)));huge.items[0].text='LONG\n'+('x 👨‍👩‍👦 星\n'.repeat(160));huge.items[1].text='</script><img src=x onerror="window.pwned=true"> $&';
 printData={kind:'todo',snapshot:huge};await preview('/todo?completed=true');await accountRows(model.todo(huge,true).rows.map(r=>({...r,id:'0-1-'+r.id})));assert.equal(await js('window.pwned||false'),false);await pdf('200-items');
 await change('#print-copies','11');assert.equal(await js('document.querySelector("#print-button").disabled'),true);await change('#print-copies','1');
 await js('window.print=()=>window.paperCalls=(window.paperCalls||0)+1;document.querySelector("#print-button").click()');assert.equal(await js('window.paperCalls'),1);
 console.log('PASS 200-item Unicode/oversized/HTML text, invalid copy counts, printable empty states and print invocation');
 const week=Array.from({length:7},(_,i)=>({date:'2026-11-'+(23+i),historyStatus:'Live',items:Array.from({length:i===3?90:3},(_,j)=>({title:'DAY '+i+' ACTION '+j+' '+('detail '.repeat(j%8)),time:j%2?'09:00':null,isCompleted:j%5===0,group:'Routine / source',sequence:j}))}));
 printData={kind:'day',snapshot:week};await preview('/week');const compact=await js('document.querySelectorAll(".print-sheet").length');await accountRows(week.flatMap((day,index)=>model.day(day,true).sections.flatMap(s=>s.rows.map(r=>({...r,id:index+'-'+r.id})))));await pdf('compact-week');
 await js('document.querySelector("#print-separate").click()');await until('document.body.classList.contains("print-ready")');assert.ok(await js('document.querySelectorAll(".print-sheet").length')>=7);assert.ok(await js('document.querySelectorAll(".print-sheet").length')>compact);await pdf('separate-week');
 await cdp('Emulation.setDeviceMetricsOverride',{width:390,height:844,deviceScaleFactor:1,mobile:false});await preview('/week?completed=false');await accountRows(week.flatMap((day,index)=>model.day(day,false).sections.flatMap(s=>s.rows.map(r=>({...r,id:index+'-'+r.id})))));
 console.log('PASS busy/compact/separate-day weeks, repeated date labels, completed options and phone-width source');
 assert.equal(await js('document.querySelector("#print-options-panel").open'),false);
 assert.equal(await js('document.querySelector("#print-pages .print-sheet").getBoundingClientRect().width < innerWidth'),true);
 await pdf('phone-week');
 await cdp('Emulation.setDeviceMetricsOverride',{width:1440,height:1000,deviceScaleFactor:1,mobile:false});
 printData={kind:'day',snapshot:week[3]};
 for(let mask=1;mask<8;mask++){
  const timed=!!(mask&1),whenever=!!(mask&2),completed=!!(mask&4);
  await preview('/day?hidePaths=true&timed='+timed+'&whenever='+whenever+'&completed='+completed);
  const visible=model.day(week[3],true).sections.filter((s,i)=>mask&(1<<i));
  await accountRows(visible.flatMap(s=>s.rows.map(r=>({...r,id:'0-'+r.id,text:r.original.title}))));
  assert.equal(await js('document.querySelector("#print-pages").innerText.includes("Routine / source")'),false);
  assert.equal(await js('[...document.querySelectorAll(".print-day-columns")].every(c=>getComputedStyle(c).gridTemplateColumns.split(" ").length===2)'),true);
  if(visible.length===1)assert.equal(await js('[...document.querySelector(".print-day-columns").children].every(c=>c.childElementCount>0)'),true);
  if(mask===1){
   assert.equal(await js('document.querySelector(".print-row-meta").textContent'),'09:00');
   await pdf('timed-only');
   await js('document.querySelector("#print-timed").click()');
   await until('!document.querySelector("#print-error").hidden&&document.querySelector("#print-button").disabled');
   await js('document.querySelector("#print-whenever").click()');
   await until('document.body.classList.contains("print-ready")');
  }
 }
 console.log('PASS seven Day Plan section combinations, compact columns and empty selection recovery');
 printData={kind:'day',snapshot:week[1]};
 observeTour=true;
 await preview('/day?completed=false');
 assert.deepEqual(await js('window.tourEvents'),['print'],'A prepared Day Plan preview completes the tour step');
 observeTour=false;
 demoPrint=true;
 await preview('/day?completed=false');
 assert.equal(await js('document.querySelector("[data-demo-suggestions] summary").textContent.trim()'),'Ideas for print preview','Demo print preview offers relevant suggestions');
 await cdp('Emulation.setEmulatedMedia',{media:'print'});
 assert.equal(await js('getComputedStyle(document.querySelector("[data-demo-suggestions]")).display'),'none','Suggestions do not appear on printed pages');
 await cdp('Emulation.setEmulatedMedia',{media:''});
 demoPrint=false;
 assert.equal(await js('document.querySelector("#print-options-panel").open'),true);
 assert.equal(await js('document.querySelector("#print-options-panel").getBoundingClientRect().right < document.querySelector("#print-proof").getBoundingClientRect().left'),true);
 assert.equal(await js('new URL(document.querySelector("#print-selection").href).searchParams.get("date")'),'2026-11-23');
 assert.equal(await js('new URL(document.querySelector("#print-selection").href).searchParams.get("completed")'),'false');
 await js('document.querySelector("#print-selection").click()');
 await until('location.pathname==="/Print/Batch"&&document.querySelectorAll("#batch-selection li").length===7');
 assert.equal(await js('document.querySelector("#batch-completed").checked'),false);
 assert.equal(await js('new FormData(document.querySelector("#batch-form")).get("completed")'),'false');
 await preview('/day?completed=false');
 await js('(()=>{const date=document.querySelector("#print-date");date.value="2026-11-25";date.dispatchEvent(new Event("input",{bubbles:true}));})()');
 assert.equal(await js('document.querySelector("#print-button").disabled&&document.querySelector("#print-pages").hidden'),true);
 await js('document.querySelector("#print-date-update").click()');
 await until('location.pathname==="/Print/Day"&&document.body.classList.contains("print-ready")');
 assert.equal(await js('document.querySelector(".print-day-block").dataset.date'),'2026-11-25');
 assert.equal(await js('document.querySelector("#print-completed").checked'),false);
 batchPicks=['1|2026-11-24|false','2||true','3||false'];readFailures=true;
 await visit('/batch-todo','document.querySelectorAll("#batch-selection li").length===3&&document.querySelector("#batch-selection").textContent.includes("unavailable")');
 assert.equal(await js('document.querySelector("#batch-prepare").disabled'),true);
 await js('[...document.querySelectorAll("#batch-selection li")].at(-1).querySelector("button[aria-label^=Remove]").click()');await until('!document.querySelector("#batch-prepare").disabled');
 await js('document.querySelectorAll("#batch-selection li")[1].querySelectorAll("[data-move]")[0].click()');
 assert.equal(await js('document.querySelector("#batch-selection input[name=pick]").value'),'2||true');
 await js('(()=>{const date=document.querySelectorAll("#batch-selection input[type=date]")[1];date.closest("details").open=true;date.value="2026-11-25";date.dispatchEvent(new Event("input",{bubbles:true}));})()');assert.equal(await js('document.querySelector("#batch-prepare").disabled'),true);
 await js('Array.from(document.querySelectorAll("#batch-selection button")).find(button=>button.textContent==="Update selection"&&!button.hidden).click()');
 await until('!document.querySelector("#batch-prepare").disabled');
 await js('document.querySelector("#print-duplex").click();document.querySelector("#batch-prepare").click()');
 await until('location.pathname==="/Print/Prepare"&&document.body.classList.contains("print-ready")');
 assert.equal(await js('document.querySelector("#print-duplex").checked'),true);
 assert.ok((await js('document.querySelector("#print-duplex-help").textContent')).includes('long edge'));
 assert.equal(await js('document.querySelector("#print-choose").getBoundingClientRect().right < document.querySelector("#print-proof").getBoundingClientRect().left'),true);
 assert.deepEqual(await js('[...document.querySelectorAll("#batch-selection strong")].map(item=>item.textContent)'),['Travel','Shopping']);
 await js('document.querySelector("#batch-selection [aria-label^=Remove]").click()');
 assert.equal(await js('document.querySelector("#print-button").disabled&&document.querySelector("#print-pages").hidden'),true);
 await cdp('Emulation.setDeviceMetricsOverride',{width:390,height:844,deviceScaleFactor:1,mobile:true});
 assert.equal(await js('document.querySelector("#print-choose .print-mobile-link").checkVisibility()&&document.querySelector("#print-proof .print-mobile-link").checkVisibility()'),true);
 await js('document.querySelector("#print-choose .print-mobile-link").click()');
 await until('location.hash==="#print-proof"&&document.activeElement.id==="print-proof"');
 await js('document.querySelector("#print-proof .print-mobile-link").click()');
 await until('location.hash==="#print-choose"&&document.activeElement.id==="print-choose"');
 assert.equal(await js('document.documentElement.scrollWidth<=innerWidth'),true);
 assert.ok(requests.every(r=>r.method==='GET'),'Printing or cancelling wrote planner data');assert.deepEqual(errors,[]);
 console.log('PASS batch failure blocks preparation, explicit removal/reordering retained, unapplied edits block preparation; all requests are GET');
 console.log('Browser: '+exe+'; '+combinations+' combinations passed. Physical scale/registration remains pending.');
}
const clock=setTimeout(()=>{console.error('Printing verification timed out');browserProcess.kill();process.exit(1);},180000);
run().catch(e=>{console.error(e);process.exitCode=1;}).finally(()=>{clearTimeout(clock);browserProcess.kill();});
