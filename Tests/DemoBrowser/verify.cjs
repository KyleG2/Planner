// Real Razor, styles and JavaScript under a headless browser. All HTTP requests are intercepted;
// no live account or SQL data is accessed. node verify.cjs <fixtures> <browser executable>
const {spawn}=require('node:child_process'),fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const dir=path.resolve(process.argv[2]),exe=process.argv[3],web=path.resolve(__dirname,'../../Planner App/wwwroot'),origin='https://demo.fixture';
const child=spawn(exe,['--headless=new','--no-sandbox','--disable-gpu','--disable-background-networking','--no-first-run','--remote-debugging-pipe','--user-data-dir='+path.join(dir,'demo-profile-'+path.basename(exe)),'about:blank'],{windowsHide:true,stdio:['ignore','ignore','pipe','pipe','pipe']});
let serial=0,buffer='',session,checks=0,stderr='',phase='intro',mode='active',held=null,holdStart=false;
let closing=false;
const pending=new Map(),errors=[],writes=[];
const targets={day:'/Plans/Day',schedule:'/Schedule',routines:'/Routines/Search',todos:'/Todos/Search',habits:'/Habits/Log',workouts:'/Workouts/Log?kind=strength',print:'/Print/Day',guide:'/Demo/Guide'};
child.stdio[3].on('error',error=>{if(!closing)errors.push(error.stack);});
child.stderr.on('data',chunk=>stderr=(stderr+chunk).slice(-2000));
child.on('exit',code=>{for(const [,reject] of pending.values())reject(Error('Browser exited '+code+': '+stderr));pending.clear();});
function command(method,params={},sid){const id=++serial;return new Promise((resolve,reject)=>{const timeout=setTimeout(()=>{pending.delete(id);reject(Error('Browser timeout: '+method+': '+stderr));},15000);pending.set(id,[result=>{clearTimeout(timeout);resolve(result);},error=>{clearTimeout(timeout);reject(error);}]);child.stdio[3].write(JSON.stringify({id,method,params,sessionId:sid})+'\0');});}
const cdp=(method,params)=>command(method,params,session);
const html=name=>fs.readFileSync(path.join(dir,name+'.html'),'utf8').replaceAll('11111111-1111-4111-8111-111111111111',phase==='fresh'?'22222222-2222-4222-8222-222222222222':'11111111-1111-4111-8111-111111111111');
async function reply(event,sid,status,body,type='application/json',headers=[]){await command('Fetch.fulfillRequest',{requestId:event.requestId,responseCode:status,responseHeaders:[{name:'Content-Type',value:type},{name:'Cache-Control',value:'no-store'},...headers],body:Buffer.from(typeof body==='string'?body:JSON.stringify(body)).toString('base64')},sid);}
async function redirect(event,sid,where){return reply(event,sid,303,'','text/plain',[{name:'Location',value:where}]);}
async function serve(event,sid){
 const url=new URL(event.request.url),p=url.pathname;
 if(p==='/Account/Login')return reply(event,sid,200,html('login'),'text/html');
 if(url.origin!==origin)return command('Fetch.failRequest',{requestId:event.requestId,errorReason:'BlockedByClient'},sid);
 if(event.request.method==='POST'){
  if(p==='/Demo/Activity')return reply(event,sid,200,{endsAtUtc:new Date(Date.now()+1800000).toISOString(),expiresAtUtc:new Date(Date.now()+7200000).toISOString()});
  if(!['/Demo/Start','/Demo/Restart','/Demo/End'].includes(p))throw Error('Unexpected mutation: '+p);
  const data=new URLSearchParams(event.request.postData||'');
  assert.ok(data.get('__RequestVerificationToken'),'Native form has antiforgery');
  if(p!=='/Demo/End')assert.match(data.get('CreationToken'),/^[a-f0-9-]{36}$/i,'Provisioning intent preserved');
  writes.push(p);
  if(p==='/Demo/Start'){phase='active';mode='active';if(holdStart){held={event,sid};return;}return redirect(event,sid,targets[data.get('Destination')]||'/Home/Index');}
  if(p==='/Demo/Restart'){phase='fresh';mode='active';return redirect(event,sid,'/Home/Index');}
  phase='intro';return redirect(event,sid,'/Demo?ended=true');
 }
 if(p==='/Demo/Status'){
  if(mode==='expired')return reply(event,sid,401,{code:'demo-expired',detail:'Your demo has ended.'});
  if(mode==='unavailable')return reply(event,sid,503,{code:'demo-unavailable'});
  const end=Date.now()+(mode==='active'?1800000:180000);
  return reply(event,sid,200,{endsAtUtc:new Date(end).toISOString(),expiresAtUtc:new Date(mode==='absolute'?end:Date.now()+7200000).toISOString(),idleMinutes:30});
 }
 if(p==='/Demo/Restart')return reply(event,sid,200,html('restart'),'text/html');
 if(p==='/Demo/Guide')return reply(event,sid,200,html('guide'),'text/html');
 if(p==='/Demo'){
  const target=url.searchParams.get('to');
  if(phase!=='intro'&&Object.hasOwn(targets,target)&&!url.searchParams.has('ended')&&!url.searchParams.has('expired')&&!url.searchParams.has('retry'))return redirect(event,sid,targets[target]);
  const name=url.searchParams.has('ended')?'ended':url.searchParams.has('expired')?'expired':url.searchParams.has('retry')?'retry':phase==='intro'?(target==='routines'?'routines-entry':target==='workouts'?'workouts-entry':target?'invalid-entry':'intro'):'resume';
  return reply(event,sid,200,html(name),'text/html');
 }
 if(['/Home/Index','/Plans/Day','/Schedule','/Routines/Search','/Todos/Search','/Habits/Log','/Workouts/Log','/Print/Day'].includes(p))return reply(event,sid,200,html('active'),'text/html');
 const file=path.resolve(web,decodeURIComponent(p).replace(/^\/+/,''));
 if(file.startsWith(web+path.sep)&&fs.existsSync(file)&&fs.statSync(file).isFile()){
  const ext=path.extname(file),type={'.js':'text/javascript','.css':'text/css','.svg':'image/svg+xml','.json':'application/json','.webmanifest':'application/manifest+json'}[ext]||'application/octet-stream';
  return reply(event,sid,200,fs.readFileSync(file).toString(),type);
 }
 return reply(event,sid,200,'',p.endsWith('.css')?'text/css':'text/plain');
}
child.stdio[4].on('data',chunk=>{buffer+=chunk;let end;while((end=buffer.indexOf('\0'))>=0){const message=JSON.parse(buffer.slice(0,end));buffer=buffer.slice(end+1);if(message.id&&pending.has(message.id)){const [resolve,reject]=pending.get(message.id);pending.delete(message.id);message.error?reject(Error(message.error.message)):resolve(message.result);}else if(message.method==='Fetch.requestPaused')serve(message.params,message.sessionId).catch(error=>errors.push(error.stack));else if(message.method==='Runtime.exceptionThrown')errors.push(message.params.exceptionDetails.exception?.description||message.params.exceptionDetails.text);}});
async function js(expression){const result=await cdp('Runtime.evaluate',{expression,awaitPromise:true,returnByValue:true,userGesture:true});if(result.exceptionDetails)throw Error(result.exceptionDetails.exception?.description||result.exceptionDetails.text);return result.result.value;}
async function until(expression){for(let i=0;i<200;i++){try{if(await js(expression))return;}catch{}await new Promise(resolve=>setTimeout(resolve,25));}throw Error('Timed out '+expression+'; errors='+errors.join('\n'));}
async function visit(route,ready){await js('window.__oldPage=true');await cdp('Page.navigate',{url:origin+route});await until('!window.__oldPage&&('+ready+')');}
async function click(selector){
 await until('document.readyState==="complete"');
 await js('document.fonts.ready.then(()=>new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve))))');
 const point=await js('(()=>{const e=document.querySelector('+JSON.stringify(selector)+');e.scrollIntoView({block:"center",behavior:"instant"});const r=e.getBoundingClientRect();return{x:r.left+r.width/2,y:r.top+r.height/2};})()');
 await cdp('Input.dispatchMouseEvent',{type:'mousePressed',button:'left',clickCount:1,...point});await cdp('Input.dispatchMouseEvent',{type:'mouseReleased',button:'left',clickCount:1,...point});
}
function check(actual,expected,message){assert.deepEqual(actual,expected,message);checks++;}
async function snapshot(name){await js('scrollTo(0,0)');const shot=await cdp('Page.captureScreenshot',{format:'png',captureBeyondViewport:false});fs.writeFileSync(path.join(dir,name+'.png'),Buffer.from(shot.data,'base64'));}
async function run(){
 const target=await command('Target.createTarget',{url:'about:blank'});session=(await command('Target.attachToTarget',{targetId:target.targetId,flatten:true})).sessionId;
 await cdp('Page.enable');await cdp('Runtime.enable');await cdp('Fetch.enable',{patterns:[{urlPattern:'*'}]});
 await cdp('Page.addScriptToEvaluateOnNewDocument',{source:'(()=>{const original=setInterval;window.setInterval=(fn,delay,...args)=>{if(delay===60000)window.__demoPoll=fn;return original(fn,delay,...args);};})();'});
 await cdp('Emulation.setDeviceMetricsOverride',{width:1365,height:900,deviceScaleFactor:1,mobile:false});
 await visit('/Account/Login','document.querySelector("input[type=password]")');
 await snapshot('login-desktop');
 check(await js('document.querySelector("h1").textContent'),'Welcome back','Normal users retain the login page');
 check(await js(`document.querySelector('a[href="https://demo.kylesplanner.co.uk/Demo"]')?.textContent`),'Try demo','Login offers the separate demo host');
 check(await js('document.querySelector("form").getAttribute("action")'),'/Account/Login','Normal login still posts to the normal account endpoint');
 const initialStatus=html('active').match(/id="demo-session-status"[^>]*>([^<]+)<\/span>/)[1];
 check(initialStatus,'Your changes are private and temporary.','Server-rendered banner matches the active client message');
 check(html('idle-warning').includes('more minutes without activity.'),true,'Initial idle warning is rendered before JavaScript');
 check(html('absolute-warning').includes('reaches its time limit'),true,'Initial absolute warning is rendered before JavaScript');
 for(const width of [1440,768,390,320]){
  await cdp('Emulation.setDeviceMetricsOverride',{width,height:900,deviceScaleFactor:1,mobile:width<768});
  await visit('/Demo','document.querySelector("[data-demo-submit]")&&window.PlannerUi');
  check(await js('document.querySelector("h1").textContent'),'Try Planner','Clear demo entry title');
  check(await js('document.querySelector("button[type=submit]").textContent.trim()'),'Try demo','Clear primary action');
  check(await js('document.querySelectorAll("input[type=password],input[name=Username]").length'),0,'No account form');
  check(await js('document.body.innerText.includes("Your demo has ended")'),false,'First-time entry is not expired');
  check(await js('document.documentElement.scrollWidth<=innerWidth+1'),true,'Entry fits viewport '+width);
  check(await js('document.querySelector(".demo-primary-action").getBoundingClientRect().height>=44'),true,'Touch-size primary action');
  check(await js('[...document.querySelectorAll(".demo-session-facts dd")].map(e=>e.textContent.trim())'),['30 minutes','2 hours'],'Visible lifetime limits');
  check(await js('document.querySelector(".demo-destination-links a").getAttribute("href")'),'/Demo?to=routines','Entry offers a shareable feature link');
  if(width===1440)await snapshot('intro-desktop');if(width===390)await snapshot('intro-mobile');
 }
 await cdp('Emulation.setDeviceMetricsOverride',{width:1365,height:900,deviceScaleFactor:1,mobile:false});
 await visit('/Demo','window.PlannerUi&&document.querySelector("button[type=submit]")');
 // Exercise a real keyboard path to the call to action and verify its visible focus treatment.
 await js('document.activeElement?.blur()');
 for(let i=0;i<8;i++){await cdp('Input.dispatchKeyEvent',{type:'keyDown',key:'Tab',code:'Tab',windowsVirtualKeyCode:9});await cdp('Input.dispatchKeyEvent',{type:'keyUp',key:'Tab',code:'Tab',windowsVirtualKeyCode:9});if(await js('document.activeElement?.matches(".demo-primary-action")'))break;}
 check(await js('document.activeElement?.matches(".demo-primary-action")'),true,'Keyboard reaches Try demo');
 check(await js('parseFloat(getComputedStyle(document.activeElement).outlineWidth)>=2'),true,'Keyboard focus is visible');
 holdStart=true;await click('.demo-primary-action');await until('document.querySelector(".demo-primary-action")?.disabled');
 check(await js('document.querySelector(".demo-primary-action").textContent'),'Preparing your planner...','Preparing state');
 await js('document.querySelector("form[data-demo-submit]").requestSubmit()');
 for(let i=0;i<200&&!held;i++)await new Promise(resolve=>setTimeout(resolve,25));
 assert.ok(held,'The initial form request reaches the server');
 check(writes.filter(p=>p==='/Demo/Start').length,1,'Duplicate submission is suppressed');
 holdStart=false;await redirect(held.event,held.sid,'/Home/Index');held=null;
 await until('document.querySelector(".demo-session-bar")&&window.PlannerDemoSession');
 check(await js(`document.querySelector('a[href="/Demo/Guide"]')?.textContent.trim()`),'Things to try','Guide is available from the demo bar');
 await click('a[href="/Demo/Guide"]');await until('document.querySelector("#demo-tour-progress")?.textContent');
 check(await js('document.querySelectorAll(".demo-guide-list li").length'),5,'Guide offers five optional activities');
 check(await js('document.querySelector(".demo-guide-list a").getAttribute("href")'),'/Plans/Day','Guide links to the actual Day Plan');
 check(await js('document.querySelector("#demo-tour-progress").textContent'),'0 of 5 completed.','Guide starts with no completed steps');
 await click('[data-tour-step="day"] .demo-tour-skip');
 check(await js('document.querySelector("#demo-tour-progress").textContent'),'0 of 5 completed · 1 skipped.','Skipping is recorded separately');
 await js('PlannerDemoTour.complete("day")');
 check(await js('document.querySelector("[data-tour-step=day] .demo-tour-step-state").textContent'),'Skipped','A skipped step stays skipped');
 await click('[data-tour-step="day"] .demo-tour-skip');
 await js('PlannerDemoTour.complete("day"); PlannerDemoTour.calendarDaySelected("2026-11-24"); PlannerDemoTour.calendarDayLoaded("2026-11-25")');
 check(await js('document.querySelector("#demo-tour-progress").textContent'),'1 of 5 completed.','Opening a different day does not complete the schedule activity');
 await js('PlannerDemoTour.calendarDaySelected("2026-11-24"); PlannerDemoTour.calendarDayLoaded("2026-11-24"); PlannerDemoTour.complete("routine"); PlannerDemoTour.complete("habit"); PlannerDemoTour.complete("print")');
 check(await js('document.querySelector("#demo-tour-progress").textContent'),'5 of 5 completed.','All five completed activities are counted');
 check(await js(`document.querySelector('.demo-session-actions a[href="/Demo/Guide"]').textContent.trim()`),'Things to try (5/5)','Demo bar shows progress without interrupting the page');
 await visit('/Demo/Guide','document.querySelector("#demo-tour-progress")?.textContent');
 check(await js('document.querySelector("#demo-tour-progress").textContent'),'5 of 5 completed.','Progress survives navigation');
 await js('localStorage.setItem("planner.test-draft","keep this")');
 await click('#demo-tour-replay');
 check(await js('document.querySelector("#demo-tour-progress").textContent'),'0 of 5 completed.','Replay resets tour progress');
 check(await js('localStorage.getItem("planner.test-draft")'),'keep this','Replay does not clear planner drafts');
 for(const width of [1440,768,390,320]){
  await cdp('Emulation.setDeviceMetricsOverride',{width,height:900,deviceScaleFactor:1,mobile:width<768});
  check(await js('document.documentElement.scrollWidth<=innerWidth+1'),true,'Guide fits viewport '+width);
 }
 await cdp('Emulation.setDeviceMetricsOverride',{width:1365,height:900,deviceScaleFactor:1,mobile:false});
 await click('.demo-guide > a');await until('!document.querySelector("#demo-guide-title")&&document.querySelector(".demo-session-bar")');
 check(await js(`document.querySelectorAll('.demo-session-actions form[action="/Demo/End"]').length`),1,'End action stays in the session bar');
 check(await js(`document.querySelector('#planner-navigation form[action="/Demo/End"]')`),null,'No duplicate hidden End action');
 await js('window.bannerMutations=0;window.bannerObserver=new MutationObserver(()=>window.bannerMutations++);window.bannerObserver.observe(document.querySelector("#demo-session-status"),{childList:true,characterData:true,subtree:true})');
 await js('window.__demoPoll()');await new Promise(resolve=>setTimeout(resolve,100));
 check(await js('window.bannerMutations'),0,'An unchanged status poll leaves banner text untouched');
 await js('window.bannerObserver.disconnect()');
 await js('localStorage.setItem("planner.test-draft","keep this");document.body.insertAdjacentHTML("beforeend",\'<textarea id="demo-test-editor">A note being edited</textarea>\');document.querySelector("#demo-test-editor").focus()');
 mode='idle';await js('window.__demoPoll()');await until('document.querySelector(".demo-session-bar").dataset.state==="warning"');
 check(await js('document.activeElement.id'),'demo-test-editor','Expiry warning does not steal focus');
 check(await js('document.querySelector("#demo-session-status").textContent.includes("without activity")'),true,'Idle warning explains how activity matters');
 mode='unavailable';await js('window.__demoPoll()');await until('document.querySelector(".demo-session-bar").dataset.state==="unavailable"');
 check(await js('localStorage.getItem("planner.test-draft")'),'keep this','Outage preserves browser recovery data');
 check(await js('document.querySelector(".demo-session-actions").hidden'),false,'Temporary outage is not a confirmed end');
 mode='active';await js('window.__demoPoll()');await until('document.querySelector(".demo-session-bar").dataset.state==="active"');
 await click('a[href="/Demo/Restart"]');await until('document.querySelector("#demo-restart-title")');
 check(await js('document.querySelector("main").innerText.includes("discarded")'),true,'Restart explains loss of current changes');
 await click('a[href="/Plans/Day"]');await until('!document.querySelector("#demo-restart-title")&&document.querySelector(".demo-session-bar")');
 check(await js('localStorage.getItem("planner.test-draft")'),'keep this','Cancelling restart keeps recovery data');
 await click('a[href="/Demo/Restart"]');await until('document.querySelector("#demo-restart-title")');
 await click('main button[type="submit"]');await until('document.body.dataset.plannerOwner==="22222222-2222-4222-8222-222222222222"&&window.PlannerDemoSession');
 check(await js('localStorage.getItem("planner.test-draft")'),null,'Restart clears the previous owner recovery data');
 check(await js('localStorage.getItem("planner.demo-tour.v1")'),null,'Restart clears the previous demo tour');
 check(writes.filter(p=>p==='/Demo/Restart').length,1,'One confirmed restart');
 for(const width of [390,320]){
  await cdp('Emulation.setDeviceMetricsOverride',{width,height:900,deviceScaleFactor:1,mobile:true});
  await visit('/Home/Index','document.querySelector(".demo-session-actions")&&window.PlannerDemoSession');
  check(await js('document.documentElement.scrollWidth<=innerWidth+1'),true,'Active page fits phone '+width);
  check(await js('getComputedStyle(document.querySelector("#planner-navigation")).display'),'none','Mobile navigation is collapsed');
  check(await js('document.querySelector(".demo-session-actions form button").getBoundingClientRect().height>=44'),true,'End remains visible and touch-sized');
  if(width===390)await snapshot('active-mobile');
 }
 mode='absolute';await js('window.__demoPoll()');await until('document.querySelector("#demo-session-status").textContent.includes("time limit")');
 check(await js('document.querySelector("#demo-session-status").textContent.includes("stay active")'),false,'Absolute limit does not promise extension');
 mode='expired';await js('fetch("/Demo/Status",{headers:{Accept:"application/json"}})');await until('document.querySelector(".demo-session-bar").dataset.state==="ended"');
 check(await js('document.querySelector(".demo-session-actions").hidden'),true,'Ended actions are removed');
 check(await js('document.querySelectorAll("#planner-demo-ended").length'),0,'Expiry uses one message region');
 check(await js('document.querySelector("#demo-session-status a").getAttribute("href")'),'/Demo?expired=true','Fresh-demo link is offered');
 await click('#demo-session-status a');await until('document.querySelector(".demo-primary-action")');
 check(await js('document.querySelector("main").innerText.includes("Your demo has ended")'),true,'Expired landing explains what happened');
 mode='active';await click('.demo-primary-action');await until('document.querySelector(".demo-session-actions")');
 await click('.demo-session-actions button[type="submit"]');await until('document.querySelector(".demo-primary-action")');
 check(await js('document.body.dataset.plannerOwner'),'','End leaves a signed-out browser page');
 check(writes.filter(p=>p==='/Demo/End').length,1,'End is sent once');
 check(await js('document.querySelector("main").innerText.includes("Your demo has ended")'),true,'End is confirmed');
 await click('form:has(input[name="Destination"][value="guide"]) button[type="submit"]');
 await until('document.querySelector("#demo-guide-title")');
 check(await js('document.querySelector("#demo-guide-title").textContent'),'Things to try','Guided entry opens the guide');
 const writesBeforeLink=writes.length;
 await js('localStorage.setItem("planner.test-draft","still here")');
 await visit('/Demo?to=workouts','location.pathname==="/Workouts/Log"&&document.querySelector(".demo-session-bar")');
 check(writes.length,writesBeforeLink,'An existing demo follows a feature link without provisioning');
 check(await js('localStorage.getItem("planner.test-draft")'),'still here','Resuming a demo preserves its existing work');
 await click('.demo-session-actions button[type="submit"]');await until('document.querySelector(".demo-primary-action")');
 await visit('/Demo?to=routines','document.querySelector("input[name=Destination][value=routines]")');
 check(await js('document.querySelector(".demo-primary-action").textContent.trim()'),'Try the routines','A new visitor can start at a chosen feature');
 check(await js('document.querySelector(".demo-destination").textContent.includes("routines")'),true,'The destination is explained before starting');
 await click('form:has(input[name="Destination"][value="routines"]) button');
 await until('location.pathname==="/Routines/Search"&&document.querySelector(".demo-session-bar")');
 check(writes.filter(p=>p==='/Demo/Start').length>=3,true,'First-time feature entry starts a demo through the protected POST');
 assert.deepEqual(errors,[],'No browser JavaScript errors');
 console.log(checks+' demo browser checks passed at desktop, tablet and 390/320px phone widths.');
}
run().then(()=>{closing=true;child.kill();}).catch(async error=>{console.error(error);if(session)try{console.error('Browser state:',await js('({url:location.href,owner:document.body?.dataset.plannerOwner,forms:[...document.forms].map(f=>({action:f.action,busy:f.getAttribute("aria-busy")}))})'),'writes:',writes,'phase:',phase);await snapshot('failure');}catch{}closing=true;child.kill();process.exitCode=1;});

