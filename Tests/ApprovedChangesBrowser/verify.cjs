// Real Razor pages, real feature JS and CSS, intercepted synthetic storage. No account mutations.
// node verify.cjs <rendered-fixtures> <Chrome-executable>
const {spawn}=require('node:child_process'),fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const dir=path.resolve(process.argv[2]),exe=process.argv[3],web=path.resolve(__dirname,'../../Planner App/wwwroot'),base='https://changes.fixture';
const browser=spawn(exe,['--headless=new','--no-sandbox','--disable-gpu','--disable-background-networking','--no-first-run','--remote-debugging-pipe','--user-data-dir='+path.join(dir,'changes-chrome-profile'),'about:blank'],{windowsHide:true,stdio:['ignore','ignore','pipe','pipe','pipe']});
let serial=0,buffer='',session,stderr='',checks=0;const pending=new Map(),errors=[],writes=[];
browser.stderr.on('data',b=>stderr=(stderr+b).slice(-2000));
browser.on('exit',code=>{for(const [,no]of pending.values())no(Error('Chrome exited '+code+': '+stderr));pending.clear();});
function command(method,params={},sessionId){const id=++serial;return new Promise((yes,no)=>{const timer=setTimeout(()=>{pending.delete(id);no(Error('CDP timeout: '+method+': '+stderr));},15000);pending.set(id,[value=>{clearTimeout(timer);yes(value);},e=>{clearTimeout(timer);no(e);}]);browser.stdio[3].write(JSON.stringify({id,method,params,sessionId})+'\0');});}
const cdp=(method,params)=>command(method,params,session);
const send=(event,status,body,type='application/json')=>cdp('Fetch.fulfillRequest',{requestId:event.requestId,responseCode:status,responseHeaders:[{name:'Content-Type',value:type},{name:'Cache-Control',value:'no-store'}],body:Buffer.from(typeof body==='string'?body:JSON.stringify(body)).toString('base64')});
const version=n=>{const b=Buffer.alloc(8);b.writeBigInt64BE(BigInt(n));return b.toString('base64');};
const template=()=>({title:'Morning',type:'Regular',start:null,entry:null,savedEntry:null,references:{},copySources:[],nodes:[{key:'r10',kind:'Step',title:'Tea',start:null,children:[],weight:0,sets:3,rest:60},{key:'r11',kind:'Container',title:'Prepare',containerId:5,start:null,children:[{key:'c12',kind:'Step',title:'Keys',start:null,children:[],weight:0,sets:3,rest:60}],weight:0,sets:3,rest:60}]});
let active=template(),rows=new Map(),counter=1,failPublish=false,uncertainPublish=false,failSave=false,workoutSaves=0;
let pushHidden=false, pushDevices=[];
let settingsSaved=false,settingsFailure=false,renameFailure=false,todoTitle="Phone dentist",listDate=null;
let referenceFailure=false,scheduleFailure=false;
let tourFixture=false, tourCheckFailure=false, tourHabitFailure=false, hintFixture=false, estimateFixture=false, lastEstimateQuery=null;
const referenceOptions=[{id:4,name:'Morning stretch',typeCode:'Regular'},{id:5,name:'Morning walk',typeCode:'Regular'}];
const workoutHtml=fs.readFileSync(path.join(dir,'workout.html'),'utf8');
let workout=JSON.parse(workoutHtml.match(/id="workout-bootstrap">([\s\S]*?)<\/script>/)[1]);
const workoutOriginal=structuredClone(workout);
const dayItems=[
 {key:'e1',kind:'E',id:1,type:'To-do',title:'Phone dentist',time:'09:00',url:'/Todos/Details/1',canCheck:true},
 {key:'e2',kind:'E',id:2,type:'Permanent list',title:'Reading list',url:'/Todos/Details/2',canCheck:false},
 {key:'r1',kind:'R',id:1,type:'Workout',title:'Push day',url:'/Workouts/Log/1',canCheck:false}
];
let assignment={repeat:true,weekdayMask:1,sameTimeEveryDay:true,time:'08:00',times:[],dates:[
 {date:'2026-11-25',isIncluded:true,overrideTime:true,time:'10:00'},
 {date:'2026-11-26',isIncluded:true,overrideTime:true,time:null}
]};
const context={today:'2026-11-24',maxDate:'2036-11-24',calendarVersion:version(1)};
const habitPage={today:'2026-11-24',editableFrom:'2026-11-19',canEditLayout:true,firstLoggedDate:'2026-11-01',deletableHabitIds:['blah','outside','added','automatic'],book:{id:'33333333-3333-4333-8333-333333333333',month:'2026-11-01',title:'Tracker',timeZoneId:'Europe/London',version:version(1),definitions:[
 {id:'number',title:'Pages read',kind:'number',match:'all',dependencies:[],versions:[{from:'2026-11-01',title:'Read',kind:'number',match:'all',dependencies:[]},{from:'2026-11-24',title:'Pages read',kind:'number',match:'all',dependencies:[]}]},
 {id:'outside',title:'Future habit',kind:'number',match:'all',dependencies:[],effectiveFrom:'2026-12-01',versions:[]},
 {id:'added',title:'Walk',kind:'success',match:'all',dependencies:[],effectiveFrom:'2026-11-24',versions:[]},
 {id:'retired',title:'Bedtime',kind:'time',match:'all',dependencies:[],retiredFrom:'2026-11-20',versions:[]},
 {id:'blah',title:'blah',kind:'number',match:'all',dependencies:[],effectiveFrom:'2026-11-01',retiredFrom:'2026-11-01',versions:[]},
 {id:'recorded',title:'Protein',kind:'number',match:'all',dependencies:[],versions:[]},
 {id:'automatic',title:'Target',kind:'success',match:'all',dependencies:[{kind:'number',habitId:'number',comparison:'over',threshold:'20'}],versions:[{from:'2026-11-01',title:'Target',kind:'success',match:'all',dependencies:[{kind:'workout',workoutKind:'any'}]},{from:'2026-11-24',title:'Target',kind:'success',match:'all',dependencies:[{kind:'number',habitId:'number',comparison:'over',threshold:'20'}]}]}
 ],records:[{habitId:'number',date:'2026-11-23',value:'8',version:version(1)},{habitId:'retired',date:'2026-11-19',value:'22:00',version:version(1)},{habitId:'recorded',date:'2026-11-23',value:'95',version:version(1)}]}};
function page(name,boot){if(hintFixture && ['calendar','day-plan','habits'].includes(name))name='demo-'+name;let html=fs.readFileSync(path.join(dir,name+'.html'),'utf8');if(estimateFixture&&name==='calendar')html=html.replace('"historyStatus":"Live"','"historyStatus":"Unavailable"');if(boot)html=html.replace(/(id="structural-bootstrap">)[\s\S]*?(<\/script>)/,'$1'+JSON.stringify(boot)+'$2');if(tourFixture)html=html.replace('data-planner-demo="false"','data-planner-demo="true"').replace(/(<script src="\/js\/site\.js[^\"]*"><\/script>)/,'$1<script src="/js/demo-tour.js"></script>');return html;}
async function serve(event){
 const url=new URL(event.request.url),p=url.pathname,body=event.request.postData?JSON.parse(event.request.postData):null;
 if(url.origin!==base)return cdp('Fetch.failRequest',{requestId:event.requestId,errorReason:'BlockedByClient'});
 if(p==='/Demo/Status'||p==='/Demo/Activity')return send(event,200,{endsAtUtc:new Date(Date.now()+1800000).toISOString(),expiresAtUtc:new Date(Date.now()+7200000).toISOString()});
 if(body && body.action!=="editor")writes.push({path:p,body});
 if(p==='/Plans/Reminders')return send(event,200,{enabled:true,devices:pushDevices,rules:[],hideDetails:pushHidden,publicKey:'AQID'});
 if(p==='/Plans/UpdateReminder'){
  if(body.action==='editor')return send(event,200,{today:context.today,max:context.maxDate,plan:{
   kind:body.kind,id:body.id,origin:body.target||context.today,scheduled:true,start:body.id===8?630:540,hasItems:body.id!==8,items:[
    {path:'root/r1/a',parents:['Morning'],title:'Breakfast',minute:540},
    {path:'root/r1/b',parents:['Morning'],title:'Tea',minute:540},
    {path:'root/c',parents:[],title:'Wash up',minute:null,after:true}]}});
  if(body.action==='preview')return send(event,200,{origin:body.target,scheduled:true,notices:[
    {slot:body.target+'T09:00:00',title:'2 items · Morning',body:'Breakfast, Tea',count:2}]});
  if(body.action==='privacy')pushHidden=body.hideDetails;
  if(body.action==='subscribe')pushDevices=[body.endpoint];
  if(body.action==='unsubscribe')pushDevices=[];
  if(body.action==='test')return send(event,200,{accepted:pushDevices.includes(body.endpoint)});
  return send(event,200,{enabled:true,devices:pushDevices,rules:[body]});
 }
 if(p==='/Routines/Search'&&(url.searchParams.has('library')||url.searchParams.has('Name')))return send(event,200,page(url.searchParams.get('page')==='2'?'library-more':'library'),'text/html');
 if(p==='/Todos/Search'&&url.searchParams.has('library'))return send(event,200,page('todo-library'),'text/html');
 if(p==='/Entries/Search'&&url.searchParams.has('library'))return send(event,200,{context,items:[{id:13,title:'Last list',type:'O',isActive:true}],totalPages:2,totalCount:13,pageNumber:2});
 if(p==='/Schedule/Day')return send(event,200,page('edit-day'),'text/html');
 if(p==='/Entries/Search' && url.searchParams.get('start')===context.today){
  const type=url.searchParams.get('type')==='A'?'A':'R';
  return send(event,200,{context,items:[8,9].map(id=>({id,type,title:'Scheduled item '+id,date:context.today,isRecurring:true,isScheduled:true})),totalPages:1,totalCount:2,pageNumber:1});
 }
 if(p==='/Entries/Data/8')return send(event,200,{context,entry:{id:8,version:version(1),type:'A',title:'Check-in',isRecurring:true,isScheduled:true,weekdayMask:2,sameTimeEveryDay:true,time:'09:00',endTime:'09:30',dates:[{date:context.today,overrideTime:true,isIncluded:true,time:'10:30',endTime:'11:00'}],times:[],items:[]}});
 if(p==='/Entries/Save')return send(event,200,{id:8});
 if(p==='/Plans/Transfer'||p==='/Entries/Save/8')return send(event,200,{saved:true});
 if(p==='/Entries/Search')return send(event,200,{context,items:[],totalPages:1,totalCount:0,pageNumber:1});
 if(p==='/Entries/Context')return send(event,200,context);
 if(p==='/Schedule')return send(event,200,page('calendar'),'text/html');
 if(p==='/Routines/Picker')return send(event,200,{items:[{id:1,name:'Morning',typeCode:'Regular',createdOnUtc:'2026-11-01T00:00:00Z'}],totalPages:1});
 if(p==='/Entries/Calendar'){
  const counts=[0,5,4,2,1,0,0],items=[];
  for(let i=0;i<42;i++){
   const date=new Date(Date.UTC(2026,9,26+i)).toISOString().slice(0,10),count=i<7?counts[i]:1;
   for(let n=0;n<count;n++)items.push({id:10000+i*10+n,date,title:'Plan '+(n+1),type:n%2?'A':'S',isActive:true,time:'09:00:00'});
  }
  return send(event,200,{context,items});
 }
 if(p==='/Settings')return send(event,200,page('settings'),'text/html');
 if(p==='/Schedule/Edit'){
  if(settingsFailure)return send(event,400,{detail:'Rejected test setting'});
  settingsSaved=body.bankHolidaysAreDaysOff;return send(event,200,{saved:true});
 }
 if(p==='/Schedule/Data'){
  if(estimateFixture){
   lastEstimateQuery=url.searchParams.get('includeEstimates');
   const data=JSON.parse(page('calendar').match(/id="schedule-data">([\s\S]*?)<\/script>/)[1]);
   data.days[0].historyStatus=lastEstimateQuery==='true'?'Estimated':'Unavailable';data.days[0].canEdit=false;
   return send(event,200,data);
  }
  return send(event,200,{...JSON.parse(page('calendar').match(/id="schedule-data">([\s\S]*?)<\/script>/)[1]),settings:{bankHolidayRegion:'scotland',bankHolidaysAreDaysOff:settingsSaved,version:version(1)}});
 }
 if(p==='/Plans/Rename'){
  if(renameFailure)return send(event,409,{detail:'Resume or discard the open editing draft.'});
  todoTitle=body.title;return send(event,200,{saved:true});
 }
 if(p==='/Todos/Details/1'&&url.searchParams.has('fixture'))return send(event,200,page('todo-detail'),'text/html');
 if(p==='/Todos/Details/2')return send(event,200,page('completed-list'),'text/html');
 if(p==='/Todos/Details/3')return send(event,200,page('empty-list'),'text/html');
 if(p==='/Routines/Details/3')return send(event,200,page('empty-routine'),'text/html');
 if(p==='/Entries/Data/2'){
  const item={id:'f5c9ddb1-1234-4eab-a983-d14f7a79b1e5',text:'Milk',position:1,isChecked:!listDate};
  return send(event,200,{entry:{id:2,type:'R',title:'Shopping checklist',version:version(1),isScheduled:!!listDate,isRecurring:true,
   completedAtUtc:listDate?null:"2026-11-24T10:00:00Z",items:[item]},context,nextDate:listDate,occurrenceDate:listDate,isLocked:!listDate,isActive:!!listDate,isTemplate:false,items:[item]});
 }
 if(p==='/Entries/Data/1')return send(event,200,{entry:{id:1,type:'S',title:todoTitle,version:version(1),date:context.today,isScheduled:true,items:[]},
  context,occurrenceDate:context.today,isLocked:false,isTemplate:false,items:[]});
 if(p==='/Plans/Day')return send(event,200,page('day-plan'),'text/html');
 if(p==='/Plans/Data'){
  const date=url.searchParams.get('date')||context.today;
  return send(event,200,{...context,date,items:date===context.today?dayItems:date==='2026-11-26'?[{key:'app',kind:'E',type:'Appointment / event',title:'Next event',origin:date,canCheck:true,isLocked:true,url:'/Schedule/Day'}]:[]});
 }
 if(p==='/Plans/Check')return tourCheckFailure?send(event,409,{detail:'Check rejected'}):send(event,200,{saved:true});
 if(p==='/Plans/Workout')return send(event,200,{id:1});
 if(p==='/Plans/Assignment'&&url.searchParams.get('id')==='8')return send(event,200,{title:'Check-in',version:version(1),calendarVersion:context.calendarVersion,type:'A',isScheduled:true,schedule:{repeat:true,weekdayMask:2,sameTimeEveryDay:true,time:'09:00',endTime:'09:30',dates:[{date:context.today,overrideTime:true,isIncluded:true,time:'10:30',endTime:'11:00'}],times:[]}});
 if(p==='/Plans/Assignment'&&url.searchParams.get('id')==='66')return send(event,200,{title:'Timed routine',version:version(1),calendarVersion:context.calendarVersion,type:'Regular',
  timing:{start:420,end:480,containers:[{key:'r2',title:'Breakfast',start:450,end:480}]},
  schedule:{repeat:true,weekdayMask:127,sameTimeEveryDay:true,times:[],dates:[]}});
 if(p==='/Plans/SaveAssignment'&&body.id===66)return send(event,200,{saved:true});
 if(p==='/Plans/Assignment'&&url.searchParams.get('id')==='2')return send(event,200,{title:'Shopping checklist',version:version(1),calendarVersion:context.calendarVersion,type:'R',isScheduled:false,schedule:{repeat:false,sameTimeEveryDay:true,times:[],dates:[]}});
 if(p==='/Plans/Assignment'&&url.searchParams.get('id')==='3')return send(event,200,{title:'Reading list',version:version(1),calendarVersion:context.calendarVersion,type:'P',isScheduled:false,schedule:assignment});
 if(p==='/Plans/Assignment')return send(event,200,{title:'Phone dentist',version:version(1),calendarVersion:context.calendarVersion,type:'T',schedule:assignment});
 if(p==='/Plans/SaveAssignment'&&body.id===2){listDate=body.schedule.dates[0].date;return send(event,200,{saved:true,date:listDate});}
 if(p==='/Plans/SaveAssignment'){
  if(scheduleFailure)return send(event,400,{detail:'Test schedule validation failure'});
  if(body.schedule.onlyOccurrence) {
   const changed=body.schedule.dates[0];
   assignment={...assignment,dates:assignment.dates.filter(link=>link.date!==changed.date).concat(changed)};
  } else assignment=body.schedule;
  return send(event,200,{saved:true});
 }
 if(p==='/Plans/Retire'){
  const draft=rows.get(body.draftId);
  if(draft?.state!=='Open'||draft.version!==body.draftVersion)return send(event,409,{detail:'Draft changed.'});
  draft.state='Discarded';return send(event,200,{saved:true});
 }
 if(p==='/Habits/Month'&&url.searchParams.get('month')==='12')return send(event,200,{...habitPage,today:'2026-12-10',editableFrom:'2026-12-05',
  book:{...habitPage.book,id:'44444444-4444-4444-8444-444444444444',month:'2026-12-01',version:null,records:[],definitions:[]}});
 if(p==='/Habits/SetupSources')return send(event,200,{months:[{id:'source',month:'2026-11-01',version:version(1),
  habits:[{title:'Pages',kind:'number'},{title:'Walk',kind:'success'}],earlier:[{id:'early',title:'Early habit',kind:'success'}]}]});
 if(p==='/Habits/Save'&&body.importMonthId)return send(event,200,habitPage);
 if(p==='/Habits/Month')return send(event,200,habitPage);
 if(p.startsWith('/Habits/Record/'))return tourHabitFailure?send(event,409,{detail:'Record rejected'}):send(event,200,habitPage);
 if(p==='/Habits/Options')return send(event,200,{entries:[],exercises:[]});
 if(p==='/Habits/Save'){
  if(body.deleteUnusedHabitId){
   habitPage.book.definitions=habitPage.book.definitions.filter(h=>h.id!==body.deleteUnusedHabitId);
   habitPage.deletableHabitIds=habitPage.deletableHabitIds.filter(id=>id!==body.deleteUnusedHabitId);
  }else{
   for(const habit of habitPage.book.definitions)if(!body.definitions.some(h=>h.id===habit.id))habit.retiredFrom=body.effectiveDate;
  }
  habitPage.book.version=version(++counter);
  return send(event,200,habitPage);
 }
 if(p==='/Habits/Log')return send(event,200,page('habits'),'text/html');
 if(p==='/Drafts/References'){
  if(referenceFailure)return send(event,503,{detail:'Test routine search failure'});
  const items=referenceOptions.filter(item=>item.name.toLowerCase().includes((url.searchParams.get('name')||'').toLowerCase()));
  return send(event,200,{items,pageNumber:1,totalPages:1,totalCount:items.length});
 }
 if(p==='/Drafts/Begin'){
  let doc=body.kind==='R'?(body.sourceId===3?{...template(),title:'New gym routine',type:'Gym',nodes:[]}:structuredClone(active)):
   {title:body.sourceId===3?'Reading list':'',type:body.sourceId===3?'P':body.type,start:null,references:{},copySources:[],nodes:[],entry:{type:body.sourceId===3?'P':body.type,title:body.sourceId===3?'Reading list':'',date:context.today,isRecurring:false,isScheduled:true,sameTimeEveryDay:true,isAllDay:false,times:[],items:[],dates:[]}};
  let row=rows.get(body.id)||[...rows.values()].find(r=>body.sourceId&&r.sourceId===body.sourceId&&r.state==='Open');
  if(!row){row={id:body.id,kind:body.kind,sourceId:body.sourceId||null,state:'Open',original:structuredClone(doc),working:doc,version:version(++counter),resultId:null};rows.set(row.id,row);}return send(event,200,row);
 }
 if(p.startsWith('/Drafts/')&&p!=='/Drafts/Edit'){
  const id=p.split('/').at(-1),row=rows.get(id);if(!row)return send(event,404,{detail:'Missing draft'});
  if(p.includes('/Data/'))return send(event,200,row);
  if(body.version!==row.version||failSave&&p.includes('/Save/'))return send(event,409,{detail:'This draft changed in another tab.'});
  if(p.includes('/Save/')){
   row.working=body.document;
   const capture=nodes=>{for(const node of nodes){if(node.kind==='Reference')row.working.references[node.referenceId]={root:{title:referenceOptions.find(option=>option.id===node.referenceId).name},version:version(1)};capture(node.children);}};
   capture(row.working.nodes);
   row.version=version(++counter);return send(event,200,row);
  }
  if(p.includes('/Discard/')){row.state='Discarded';row.version=version(++counter);return send(event,200,row);}
  if(p.includes('/Publish/')){
   if(failPublish)return send(event,409,{detail:'A source changed. Review your retained draft.'});
   row.state='Committed';row.resultId=1;row.version=version(++counter);active=structuredClone(row.working);
   if(uncertainPublish)return cdp('Fetch.failRequest',{requestId:event.requestId,errorReason:'ConnectionClosed'});return send(event,200,row);
  }
 }
 if(p==='/Workouts/Save/1'){
  assert.equal(body.expectedVersion,workout.workout.header.version);workoutSaves++;
  workout.workout.items=body.items.map((i,index)=>({...i,exerciseName:workout.options.exercises.find(e=>e.id===i.exerciseId).name,position:index+1,setCount:i.sets.length}));
  workout.workout.header.version=version(++counter);
  return send(event,200,{version:workout.workout.header.version,startedAtUtc:'2026-11-24T20:00:00Z',finishedAtUtc:null});
 }
 if(p==='/Todos/Create')return send(event,200,page('todos'),'text/html');
 if(p==='/Routines/Create')return send(event,200,page('routine-create'),'text/html');
 if(p==='/Drafts/Edit')return send(event,200,page('draft',{id:url.searchParams.get('id'),kind:url.searchParams.get('kind')||'R',sourceId:url.searchParams.has('sourceId')?Number(url.searchParams.get('sourceId')):null,type:url.searchParams.get('type'),returnUrl:'/Routines/Search'}),'text/html');
 if(p==='/Workouts/Previous')return send(event,200,page('history'),'text/html');
 if(p==='/Workouts/Search' && url.searchParams.has('page')){
  const pageNumber=Number(url.searchParams.get('page'));
  return send(event,200,{pageNumber,totalPages:2,totalCount:11,items:Array.from({length:pageNumber===1?10:1},(_,i)=>({
   id:1+i,localDate:context.today,title:i===0?'Long'+('workout'.repeat(20)):'Quick workout',linkedRoutineName:'Legs '+('test'.repeat(16)),startedAtUtc:'2026-11-24T09:00:00Z',finishedAtUtc:'2026-11-24T10:00:00Z',isFinalized:true
  }))});
 }
 if(p==='/Workouts/Log/1')return send(event,200,workoutHtml.replace(/(id="workout-bootstrap">)[\s\S]*?(<\/script>)/,'$1'+JSON.stringify(workout)+'$2'),'text/html');
 if(['/Routines/Details/1','/Routines/Search','/Todos/Details/1'].includes(p))return send(event,200,'<html><body id="destination">Saved destination</body></html>','text/html');
 const file=path.join(web,...p.split('/').filter(Boolean));if(fs.existsSync(file)&&fs.statSync(file).isFile())return send(event,200,fs.readFileSync(file,'utf8'),p.endsWith('.js')?'text/javascript':p.endsWith('.css')?'text/css':p.endsWith('.svg')?'image/svg+xml':'text/plain');
 return send(event,404,'','text/plain');
}
browser.stdio[4].on('data',chunk=>{buffer+=chunk;let end;while((end=buffer.indexOf('\0'))>=0){const message=JSON.parse(buffer.slice(0,end));buffer=buffer.slice(end+1);if(message.id&&pending.has(message.id)){const [yes,no]=pending.get(message.id);pending.delete(message.id);message.error?no(Error(message.error.message)):yes(message.result);}else if(message.method==='Fetch.requestPaused')serve(message.params).catch(e=>errors.push(e.stack));else if(message.method==='Page.javascriptDialogOpening')cdp('Page.handleJavaScriptDialog',{accept:true});else if(message.method==='Runtime.exceptionThrown')errors.push(message.params.exceptionDetails.exception?.description||message.params.exceptionDetails.text);}});
async function js(expression){const r=await cdp('Runtime.evaluate',{expression,awaitPromise:true,returnByValue:true,userGesture:true});if(r.exceptionDetails)throw Error(r.exceptionDetails.exception?.description||r.exceptionDetails.text);return r.result.value;}
async function until(expression){for(let i=0;i<220;i++){try{if(await js(expression))return;}catch{}await new Promise(r=>setTimeout(r,30));}throw Error('Timed out '+expression+'; errors='+errors.join('\n')+'; page='+await js('document.body.innerText.slice(0,1000)'));}
async function visit(route,ready){await js('window.__fixtureNavigating=true');await cdp('Page.navigate',{url:base+route});await until('!window.__fixtureNavigating&&('+ready+')');}
async function reload(ready){await js('window.__fixtureNavigating=true');await cdp('Page.reload');await until('!window.__fixtureNavigating&&('+ready+')');}
async function input(selector,value){await js(`(()=>{const e=document.querySelector(${JSON.stringify(selector)});e.value=${JSON.stringify(value)};e.dispatchEvent(new Event('input',{bubbles:true}));e.dispatchEvent(new Event('change',{bubbles:true}));})()`);}
async function click(selector){await js(`document.querySelector(${JSON.stringify(selector)}).click()`);}
async function pointerClick(selector){
 const point=await js(`(()=>{const button=document.querySelector(${JSON.stringify(selector)});button.scrollIntoView({block:"center",behavior:"instant"});const rect=button.getBoundingClientRect();return {x:rect.left+rect.width/2,y:rect.top+rect.height/2};})()`);
 await cdp('Input.dispatchMouseEvent',{type:'mousePressed',button:'left',clickCount:1,...point});
 await cdp('Input.dispatchMouseEvent',{type:'mouseReleased',button:'left',clickCount:1,...point});
}
function check(actual,expected,message){assert.deepEqual(actual,expected,message);checks++;}
async function screenshot(name){const shot=await cdp("Page.captureScreenshot",{format:"png",captureBeyondViewport:false});fs.writeFileSync(path.join(dir,name+".png"),Buffer.from(shot.data,"base64"));}
async function freshDraft(){rows.clear();active=template();await visit('/Drafts/Edit?kind=R&sourceId=1','document.querySelector("#draft-name")&&!document.querySelector("#draft-publish").disabled');}
async function run(){
 const target=await command('Target.createTarget',{url:'about:blank'});session=(await command('Target.attachToTarget',{targetId:target.targetId,flatten:true})).sessionId;
 await cdp('Page.enable');await cdp('Runtime.enable');await cdp('Fetch.enable',{patterns:[{urlPattern:'*'}]});await cdp('Emulation.setDeviceMetricsOverride',{width:1365,height:1000,deviceScaleFactor:1,mobile:false});
 await visit('/Todos/Create','document.querySelectorAll("[data-kind]").length===3');
 check(await js('[...document.querySelectorAll("[data-kind] h2")].map(e=>e.textContent)'),['Single to-do','To-do list','Permanent list'],'Exactly three choices');
 await js('document.querySelector("[data-planner-help=single]").focus()');
 check(await js('document.querySelector("#"+document.activeElement.getAttribute("aria-describedby")).hidden'),false,'Help appears on focus');
 await cdp('Input.dispatchKeyEvent',{type:'keyDown',key:'Escape',code:'Escape'});check(await js('[...document.querySelectorAll(".planner-help-popup")].every(p=>p.hidden)'),true,'Escape closes help');
 await visit('/Routines/Create','document.querySelector("[data-planner-help=routine]")?.dataset.helpReady');await js('document.querySelector("[data-planner-help=routine]").dispatchEvent(new MouseEvent("mouseenter"))');
 check(await js('document.querySelector(".planner-help-popup").hidden'),false,'Routine type help appears on hover');
 await visit('/Drafts/Edit?kind=E&type=S','document.querySelector("#draft-name")');
 await input('#draft-name','Phone dentist');
 check(await js('document.querySelector("#draft-content [data-schedule]")'),null,'Creation page scheduling controls stay inside the modal');
 await click('[data-edit-schedule]');
 await until('document.querySelector(".entry-dialog[open] [data-schedule=repeat]")');
 check(await js('document.querySelector(".entry-dialog").textContent.includes("Push reminders")'),true,'New draft explains when push reminders become available');
 await click('[data-schedule=calendar]');
 await click('[data-day="2026-11-27"]');await click('[data-schedule=next]');
 await click('[data-day="2026-12-02"]');await click('[data-schedule=prev]');
 check(await js('[...document.querySelectorAll(".schedule-month [aria-pressed=true]")].map(b=>b.dataset.day)'),[context.today,'2026-11-27'],'Selected dates survive month changes');
 await click('[data-schedule=calendarDone]');
 check(await js('document.querySelectorAll("[data-link-date]").length'),3,'Use dates returns both months');
 await click('[data-link-date="2026-11-27"] [data-remove-link]');await click('[data-link-date="2026-12-02"] [data-remove-link]');
 await click('[data-open=rulePage]');
 await click('[data-schedule=repeat]');await click('[data-entry-bit="1"]');
 await click('[data-field=kind]');await input('[data-field=kind]','W');
 await click('[data-match=A]');
 check(await js('document.querySelector("[data-field=mode]").value'),'A','Either combines weekdays and category');
 await click('[data-match=O]');
 await input('[data-field=kind]','');
 await click('[data-schedule=rulePageDone]');
 await click('[data-open=clocks]');
 await input('[data-schedule=style]','gradual');
 await input('[data-schedule=time]','08:00');
 await input('[data-schedule=frequency]','2');
 await input('[data-schedule=limit]','07:40');
 check(await js('document.querySelector("[data-schedule=example]").textContent.includes("07:40")'),true,'Preview stops on the chosen limit');
 await screenshot('schedule-gradual');
 await input('[data-schedule=style]','fixed');await input('[data-schedule=time]','');
 await click('[data-schedule=clocksDone]');await screenshot('schedule-modal-desktop');
 await new Promise(resolve=>setTimeout(resolve,750));
 check([...rows.values()].find(r=>r.kind==='E').working.schedule,undefined,'Modal edits do not autosave into the item before Save schedule');
 await pointerClick('.entry-dialog [data-entry-close]');
 await until('document.querySelector(".entry-dialog h2").textContent==="Discard unsaved changes?"');
 await pointerClick('.entry-dialog [data-entry-close]');
 await until('document.querySelector(".entry-dialog [data-entry-bit]")');
 check(await js(`document.querySelector('[data-entry-bit="1"]').getAttribute("aria-pressed")`),'true','Keep editing preserves pending scheduling choices');
 await pointerClick('.entry-dialog [type=submit]');
 await until('!document.querySelector(".entry-dialog").open');
 await until('document.querySelector("#draft-status").textContent.startsWith("Draft saved")');
 const single=[...rows.values()].find(r=>r.kind==='E');
 check(single.working.schedule.weekdayMask,1,'Single to-do draft retains its selected weekday');
 check(single.working.schedule.repeat,true,'Recurrence is staged before publication');
 check(await js('document.querySelector("#draft-view-saved").hidden'),true,'No redundant single to-do review');

 await cdp('Emulation.setDeviceMetricsOverride',{width:390,height:844,deviceScaleFactor:1,mobile:true});
 for(const route of ['/Drafts/Edit?kind=R&sourceId=1','/Drafts/Edit?kind=R&sourceId=3','/Drafts/Edit?kind=E&type=O','/Drafts/Edit?kind=E&type=R','/Drafts/Edit?kind=E&type=P','/Drafts/Edit?kind=E&type=T']){
  await visit(route,'document.querySelector("[data-edit-schedule]")');
  const previousSchedules=JSON.stringify([...rows.values()].map(row=>row.working.schedule));
  check(await js('document.querySelector("#draft-content [data-schedule]")'),null,'Scheduling stays modal on '+route);
  await pointerClick('[data-edit-schedule]');
  await until('document.querySelector(".entry-dialog[open] [data-schedule=time]")');
  if(route.includes('sourceId='))await until('document.querySelector(".plan-reminder [data-mode]")');
  check(await js('!!document.querySelector(".plan-reminder")'),true,'Schedule includes reminder setup on '+route);
  check(await js('document.documentElement.scrollWidth<=innerWidth+1'),true,'Scheduling fits the phone on '+route);
  if(route==='/Drafts/Edit?kind=R&sourceId=1'){
   await screenshot('schedule-modal-mobile');
   await click('[data-schedule=calendar]');
   await screenshot('schedule-picker-mobile');
   check(await js('document.querySelector(".entry-dialog").scrollWidth<=document.querySelector(".entry-dialog").clientWidth+1'),true,'Mobile picker fits');
   await click('[data-schedule=back]');
   await click('[data-open=rulePage]');
   await click('[data-schedule=repeat]');
   await click('[data-entry-bit="1"]');
   await screenshot('schedule-repeat-mobile');
   await click('[data-schedule=repeat]');
   await click('[data-schedule=rulePageDone]');
  }
  await input('.entry-dialog [data-schedule=time]','07:45');
  await pointerClick('.entry-dialog [data-entry-close]');
  await until('document.querySelector(".entry-dialog h2").textContent==="Discard unsaved changes?"');
  await pointerClick('.entry-dialog [type=submit]');
  await until('!document.querySelector(".entry-dialog").open');
  check(JSON.stringify([...rows.values()].map(row=>row.working.schedule)),previousSchedules,'Cancelling leaves schedules unchanged on '+route);
 }
 await cdp('Emulation.setDeviceMetricsOverride',{width:1365,height:1000,deviceScaleFactor:1,mobile:false});
 await visit('/Drafts/Edit?kind=E&type=P','document.querySelector(".draft-add-todo")');await click('.draft-add-todo');
 await input('[data-draft-key] textarea','First');await click('.draft-add-todo');
 await input('[data-draft-key]:last-child textarea','Second');
 await click('[data-draft-key]:last-child [aria-label="Move up"]');
 check(await js('document.querySelector("[data-draft-key] textarea").value'),'Second','Keyboard reorder preserves the row');
 check(await js('document.activeElement.dataset.draftKey===document.querySelector("[data-draft-key]").dataset.draftKey'),true,'Reorder keeps focus on the moved item');
 check(await js('document.querySelector("#draft-content").textContent.includes("Copy")'),false,'Permanent list has no clipboard commands');
 for(const width of [1440,390,320]){
  await cdp('Emulation.setDeviceMetricsOverride',{width,height:900,deviceScaleFactor:1,mobile:false});
  check(await js('Math.abs(document.querySelector(".draft-add-todo").getBoundingClientRect().height-document.querySelector(".draft-node").getBoundingClientRect().height)<=1'),true,'Compact Add tile height at '+width+'px');
 }
 await cdp('Emulation.setDeviceMetricsOverride',{width:1365,height:1000,deviceScaleFactor:1,mobile:false});
 await until('document.querySelector("#draft-status").textContent.startsWith("Draft saved")');
 await js('PlannerSchedule.open("E",1,{occurrence:"2026-11-25"})');
 await until('document.querySelector(".entry-dialog [data-schedule=scope]")');
 check(await js('document.querySelector(".entry-dialog [data-schedule=rows] input[type=time]").value'),'10:00','Occurrence prefills date-specific time');
 await input('.entry-dialog [data-schedule=rows] input[type=time]','11:20');
 await click('.entry-dialog [type=submit]');
 await until('!document.querySelector(".entry-dialog").open');
 const scheduled=writes.filter(request=>request.path==='/Plans/SaveAssignment');
 check(scheduled.length,1,'Explicit schedule save submits one assignment');
 check(scheduled[0].body.schedule.onlyOccurrence,'2026-11-25','Standalone editor applies only the dated occurrence');
 check(scheduled[0].body.schedule.dates,[{date:'2026-11-25',isIncluded:true,overrideTime:true,time:'11:20',endTime:null}],'One-occurrence save leaves unrelated dates out of the mutation');
 await js('PlannerSchedule.open("R",66,{occurrence:"2026-11-25"})');
 await until('document.querySelector(".entry-dialog [data-containers] input")');
 check(await js('document.querySelector(".entry-dialog [data-schedule=rows] input[type=time]").value'),'07:00','Inherited start displayed on occurrence');
 await input('.entry-dialog [data-schedule=rows] input[type=time]','23:45');
 await input('.entry-dialog [data-containers] input','15');
 check(await js('document.querySelector(".entry-dialog [data-warning]").textContent.includes("midnight")'),true,'Warn before shifting past midnight');
 await click('.entry-dialog [data-containers]');await click('.entry-dialog [data-anchor] ~ button');
 check(await js('document.querySelector(".entry-dialog [data-schedule=rows] input[type=time]").value'),'07:00','Reset restores inherited time');
 check(await js('document.querySelector(".entry-dialog [data-containers] input").value'),'0','Reset clears container offset');
 await input('.entry-dialog [data-schedule=rows] input[type=time]','08:30');
 await input('.entry-dialog [data-containers] input','10');
 await click('.entry-dialog [type=submit]');
 await until('!document.querySelector(".entry-dialog").open');
 const routineChange=writes.filter(w=>w.path==='/Plans/SaveAssignment').at(-1).body.schedule;
 check(routineChange.onlyOccurrence,'2026-11-25','Routine timing is scoped to one occurrence');
 check(routineChange.containerShifts,[{key:'r2',minutes:10,single:true,from:'2026-11-25'}],'Container adjustment stays local to this date');
 const seriesChange=await js(`(()=>{
   const holder=document.createElement("div");
   const editor=PlannerSchedule.mount(holder,{repeat:true,weekdayMask:127,sameTimeEveryDay:true,time:"08:00",times:[],
    dates:["2026-11-25","2026-11-26"].map(date=>({date,isIncluded:true,overrideTime:true,time:"11:00"}))},
    {today:"2026-11-24",maxDate:"2026-12-01"},{kind:"R",series:true,occurrence:"2026-11-25",timing:{start:420,end:480,containers:[]}});
   const scope=holder.querySelector("[data-schedule=scope]");scope.value="series";scope.dispatchEvent(new Event("change",{bubbles:true}));
   const time=holder.querySelector("[data-schedule=time]");time.value="09:15";time.dispatchEvent(new Event("input",{bubbles:true}));
   return editor.read();
 })()`);
 check([seriesChange.effectiveFrom,seriesChange.time,...seriesChange.dates.map(d=>d.overrideTime)],['2026-11-25','09:15',false,true],'Series starts on the selected date and keeps later exceptions');

 await freshDraft();
 check(await js('document.querySelector("[data-add-link]").textContent'),'+ Add linked routine','Linked routine Add button matches the other Add actions');
 await input('#draft-name','Morning revised');await input('#draft-title-c12','Wallet');
 await until('document.querySelector("#draft-status").textContent.startsWith("Draft saved")');
 check(active.title,'Morning','Autosave leaves active definition alone');check([...rows.values()].find(r=>r.kind==='R').working.nodes[1].children[0].key,'c12','Nested item keeps identity');
 await reload('document.querySelector("#draft-name")?.value==="Morning revised"');check(await js('document.querySelector("#draft-title-c12").value'),'Wallet','Server draft survives reload');
 await js('[...document.querySelectorAll("#draft-content > .draft-node-actions button")].find(b=>b.textContent==="+ Add step").click()');
 await until('document.querySelector("#draft-status").textContent.startsWith("Draft saved")');check([...rows.values()].find(r=>r.kind==='R').working.nodes.length,3,'Incomplete added item is server-backed');
 const blankKey=[...rows.values()].find(r=>r.kind==='R').working.nodes.at(-1).key;await input('#draft-title-'+blankKey,'Leave');
 await click('#draft-cancel');await until('document.querySelector("#draft-confirm").open');await click('#draft-confirm button[value=accept]');await until('document.querySelector("#destination")');
 check(active.title,'Morning','Cancel leaves active name alone');check(active.nodes.length,2,'Cancel discards added structure');
 await freshDraft();await input('#draft-name','Retained after failure');await until('document.querySelector("#draft-status").textContent.startsWith("Draft saved")');failPublish=true;await click('#draft-publish');await until('document.querySelector("#draft-error").textContent.includes("source changed")');
 check(active.title,'Morning','Rejected publish leaves active data unchanged');check(await js('!document.querySelector("#draft-conflict-help").hidden&&!document.querySelector("#draft-download").disabled'),true,'Conflict exposes review and draft export tools');check([...rows.values()].find(r=>r.state==='Open').working.title,'Retained after failure','Rejected publish retains draft');
 await until('!document.querySelector("#draft-publish").disabled');
 failPublish=false;uncertainPublish=true;await click('#draft-publish');await until('document.querySelector("#destination")');check(active.title,'Retained after failure','Uncertain response resolves committed receipt');uncertainPublish=false;
 await freshDraft();failSave=true;await input('#draft-name','Unsynced tab');await until('document.querySelector("#draft-publish").disabled&&document.querySelector("#draft-error").textContent.includes("another tab")');
 check(await js('Object.keys(sessionStorage).some(k=>k.startsWith("planner.structural.")&&sessionStorage[k].includes("Unsynced tab"))'),true,'Conflict retains local recovery');check(active.title,'Morning','Conflict leaves active data alone');failSave=false;
 await visit('/Workouts/Log/1','document.querySelectorAll("[data-remove-exercise]").length===2');
 check(await js('[...document.querySelectorAll("[data-remove-exercise]")].every(b=>getComputedStyle(b).display==="none"||getComputedStyle(b).visibility==="hidden")'),true,'Removal hidden in log mode');await click('#workout-edit-toggle');
 check(await js('[...document.querySelectorAll("[data-remove-exercise]")].every(b=>getComputedStyle(b).display!=="none"&&getComputedStyle(b).visibility!=="hidden")'),true,'Removal visible in edit mode');
 await cdp('Emulation.setDeviceMetricsOverride',{width:390,height:844,deviceScaleFactor:1,mobile:true});
 check(await js('document.documentElement.scrollWidth<=innerWidth'),true,'Workout edit layout fits phone viewport');
 check(await js('[...document.querySelectorAll("[data-remove-exercise]")].every(b=>{const r=b.getBoundingClientRect(),p=b.closest("article").getBoundingClientRect();return r.left>=p.left&&r.right<=p.right&&r.height>=24;})'),true,'Exercise removal buttons fit their cards');
 await cdp('Emulation.setDeviceMetricsOverride',{width:1365,height:1000,deviceScaleFactor:1,mobile:false});
 await click('[data-remove-exercise]');await until('document.querySelector("#workout-dialog").open');check(workoutSaves,0,'Removal waits for confirmation');
 await click('#workout-dialog button[type=submit]');await until('document.querySelectorAll("[data-remove-exercise]").length===1');await until('document.querySelector("#workout-save-state")?.textContent.includes("saved")||document.querySelector("#workout-save-status")?.textContent.includes("saved")');
 check(workout.workout.items.length,1,'Removed exercise omitted from saved snapshot');check(workout.workout.items[0].exerciseId,2,'Other exercise retained');check(workout.workout.items[0].sets[0].reps,12,'Other measurements retained');check(workout.options.exercises.length,2,'Catalogue retained');
 await reload('document.querySelectorAll("[data-remove-exercise]").length===1');check(await js('document.querySelector("#workout-items").textContent.includes("Press")'),false,'Removed exercise stays removed on reload');
 workout.workout.header.isLocked=true;await reload('document.querySelector("#workout-edit-toggle")?.disabled');check(workoutSaves,1,'Locked workout cannot issue removal save');
 workout=structuredClone(workoutOriginal);workout.workout.items=[];
 await reload('document.querySelector("#workout-edit-empty")?.checkVisibility()');
 check(await js('document.querySelector("#workout-add-bottom").checkVisibility()'),false,'Fresh workout hides the Add exercise card in log mode');
 const workoutMenuX=await js('document.querySelector("#workout-menu").getBoundingClientRect().right');
 await pointerClick('#workout-edit-empty');
 check(await js('document.querySelector("#workout-app").classList.contains("is-editing") && document.activeElement.id==="workout-add-bottom"'),true,'Empty workout action enters edit mode and focuses Add exercise');
 check(await js('document.querySelector("#workout-menu").getBoundingClientRect().right'),workoutMenuX,'Workout menu keeps its position in edit mode');
 await pointerClick('#workout-title');
 check(await js('document.activeElement===document.querySelector("#workout-title input")'),true,'Clicking the workout title opens inline rename in edit mode');
 await js('document.activeElement.dispatchEvent(new KeyboardEvent("keydown",{key:"Escape",bubbles:true}))');
 check(await js('document.querySelector("#workout-add-bottom").getBoundingClientRect().height>=192'),true,'Fresh workout Add exercise remains full-sized');
 await pointerClick('#workout-edit-toggle');
 await until('!document.querySelector("#workout-add-bottom").checkVisibility()');
 check(await js('document.querySelector(".workout-kind-switch")===null'),true,'Active strength logger hides type choices');
 await js('document.querySelector("#workout-items").insertAdjacentHTML("beforebegin",`<div><input id="cardio-distance" type="number" min="0" max="99999.999" step="0.001" value="1"><button data-distance-step="1">+</button></div><input id="exercise-weight" type="number" min="0" max="999999.99" step="0.01" value="12.25">`)');
 await until('document.querySelector("#exercise-weight").dataset.decimalReady');
 await js('document.querySelector("#exercise-weight").dispatchEvent(new KeyboardEvent("keydown",{key:"ArrowUp",bubbles:true}))');
 check(await js('document.querySelector("#exercise-weight").value'),'12.35','Weight arrow preserves existing hundredths');
 for(let tap=0;tap<10;tap++)await click('[data-distance-step="1"]');
 check(await js('document.querySelector("#cardio-distance").value'),'2','Ten distance taps produce one kilometre exactly');
 const point=await js('(()=>{const b=document.querySelector("[data-distance-step]");b.scrollIntoView({block:"center"});const r=b.getBoundingClientRect();return {x:r.x+r.width/2,y:r.y+r.height/2}})()');
 await cdp('Input.dispatchMouseEvent',{type:'mousePressed',button:'left',clickCount:1,...point});
 await new Promise(resolve=>setTimeout(resolve,470));
 await cdp('Input.dispatchMouseEvent',{type:'mouseReleased',button:'left',clickCount:1,...point});
 const held=await js('Number(document.querySelector("#cardio-distance").value)');
 check(held>=2.3,true,'Holding distance repeats after the initial step');
 await new Promise(resolve=>setTimeout(resolve,200));
 check(await js('Number(document.querySelector("#cardio-distance").value)'),held,'Releasing stops distance repeat');
 await visit('/Settings','document.querySelector("#settings-form").onsubmit');
 await until('!document.querySelector("[data-push-privacy]").hidden');
 check(await js('document.querySelector("#push-private").checked'),false,'Show plan details by default');
 await click('#push-private');
 await until('document.querySelector("#push-private").checked && !document.querySelector("#push-private").disabled');
 check(pushHidden,true,'Privacy preference sent');
 await visit('/Settings','document.querySelector("#push-private")?.checked');
 check(await js('document.querySelectorAll(".push-help").length'),3,'Mobile setup and troubleshooting instructions');
 await js(`Object.defineProperty(navigator,"userAgent",{configurable:true,value:"iPhone"});
     window.dispatchEvent(new Event("focus"))`);
 await until('document.querySelector("[data-push-ios]").open && document.querySelector("[data-push-toggle]").hidden');
 await js(`Object.defineProperty(navigator,"standalone",{value:true});
     window.Notification={permission:"denied",requestPermission:async()=>Notification.permission="granted"};
     window.PushManager=function(){};
     const simulated={endpoint:"https://fcm.googleapis.com/test",toJSON:()=>({keys:{auth:"sample",p256dh:"sample"}}),unsubscribe:async()=>{window.localSub=null;}};
     const registration={pushManager:{getSubscription:async()=>window.localSub,subscribe:async()=>window.localSub=simulated}};
     Object.defineProperty(navigator,"serviceWorker",{value:{getRegistration:async()=>registration,register:async()=>registration,ready:Promise.resolve(registration)}});
     window.dispatchEvent(new Event("focus"))`);
 await until('document.querySelector("[data-push-state]").textContent.includes("blocked")');
 await js('Notification.permission="default";window.dispatchEvent(new Event("focus"))');
 await until('!document.querySelector("[data-push-toggle]").hidden');
 await click('[data-push-toggle]');
 await until('!document.querySelector("[data-push-test]").hidden && !document.querySelector("[data-push-test]").disabled');
 await click('[data-push-test]');
 await until('document.querySelector("[data-push-feedback]").textContent.includes("accepted") && !document.querySelector("[data-push-test]").disabled');
 check(writes.at(-1).body.action,"test","Test targets current browser without editing plans");
 await click('[data-push-toggle]');
 await until('document.querySelector("[data-push-state]").textContent.includes("Permission granted")');
 check(pushDevices.length,0,"Disabling removes subscription even with permission granted");
 await click('#bank-days-off');await click('#settings-form [type=submit]');
 await until('document.querySelector("#settings-save-state").textContent==="All changes saved."');
 check(settingsSaved,true,'Bank holiday preference saves in Settings');
 check(await js('!document.querySelector(".planner-toast") && document.querySelector("#schedule-notice").hidden'),true,'Settings shows only the inline acknowledgement');
 settingsFailure=true;await click('#bank-days-off');await click('#settings-form [type=submit]');
 await until('document.querySelector("#settings-save-state").textContent.includes("Rejected test setting")');
 check(await js('!document.querySelector("#bank-days-off").checked && !document.querySelector("#settings-form [type=submit]").disabled'),true,'Settings validation failure retains input and retry');
 settingsFailure=false;await click('#settings-form [type=submit]');
 await until('document.querySelector("#settings-save-state").textContent==="All changes saved."');
 check(settingsSaved,false,'Bank holiday preference can be saved in the other direction');

 await visit('/Todos/Details/1?fixture=1','document.querySelector("[data-todo-title]")');
 check(await js('document.querySelector("#todos-app .back-link").getAttribute("href")'),'/Todos/Search?name=Phone','Details Back carries the filtered search context');
 await click('[data-todo-title]');await input('[data-todo-title] input','Book dentist');
 await js('(()=>{const input=document.querySelector("[data-todo-title] input");input.dispatchEvent(new KeyboardEvent("keydown",{key:"Enter",bubbles:true}));input.blur();})()');
 await until('document.querySelector("[data-todo-title]").textContent==="Book dentist"');
 check(writes.filter(request=>request.path==='/Plans/Rename').length,1,'Enter plus blur sends one live rename');
 renameFailure=true;await click('[data-todo-title]');await input('[data-todo-title] input','Pending title');
 await js('document.querySelector("[data-todo-title] input").blur()');
 await until('document.querySelector("[data-todo-title]").nextElementSibling.textContent.includes("Resume or discard")');
 check(await js('document.querySelector("[data-todo-title] input").value'),'Pending title','A blocked live rename retains the text');
 await js('document.querySelector("[data-todo-title] input").dispatchEvent(new KeyboardEvent("keydown",{key:"Escape",bubbles:true}))');
 check(await js('document.querySelector("[data-todo-title]").textContent'),'Book dentist','Escape restores the saved title');
 await visit('/Todos/Details/2','document.querySelector("[data-check]:checked")');
 check(await js('!document.querySelector("#todo-details").textContent.includes("Edit template for future lists") && !document.querySelector("#todo-details").textContent.includes("Start a fresh list")'),true,'The two legacy reusable-list shortcuts are gone');
 for(const width of [1440,390,320]){
  await cdp('Emulation.setDeviceMetricsOverride',{width,height:900,deviceScaleFactor:1,mobile:false});
  await js('document.querySelector("[data-todo-title]").textContent="A shopping checklist with a long title that wraps at narrow widths"');
  check(await js('(()=>{const row=document.querySelector("#todo-details .routine-heading").getBoundingClientRect();const menu=document.querySelector("#todo-options button").getBoundingClientRect();return Math.abs(row.top-menu.top)<=1 && Math.abs(row.right-menu.right)<=1})()'),true,'To-do ellipsis sits at the top-right at '+width+'px');
 }
 await cdp('Emulation.setDeviceMetricsOverride',{width:1365,height:1000,deviceScaleFactor:1,mobile:false});
 await click('#todo-options > button');await click('#todo-schedule-link');
 await until('document.querySelector(".entry-dialog [data-schedule=add]")');
 await input('.entry-dialog [data-schedule=date]','2026-11-26');await click('.entry-dialog [data-schedule=add]');
 check(await js('!!document.querySelector("[data-check]:checked")'),true,'Opening the scheduler keeps the old checklist checked until Save');
 await click('.entry-dialog [type=submit]');
 await until('new URLSearchParams(location.search).get("date")==="2026-11-26" && document.querySelector("[data-check]:not(:checked):not(:disabled)")');
 check(listDate,'2026-11-26','Scheduling a completed reusable list opens the new unchecked occurrence');
 await visit('/Plans/Day?date=2026-11-24&item=e2','document.querySelectorAll(".plan-card").length===3');
 check(await js('document.querySelector(".reminder-target")?.dataset.planItem'),"e2","A notification highlights its Day Plan card");
 check(await js('document.querySelectorAll(".plan-card-check").length'),1,'Only the tickable card reserves checkbox space');
 check(await js('document.querySelector("#plan-status").textContent'),'','No remaining/completed summary');
 check(await js('document.querySelector(".plan-type-gym").textContent.includes("Gym routine")'),true,'Gym card has a type label');
 check(await js('getComputedStyle(document.querySelector(".plan-type-gym")).backgroundColor !== getComputedStyle(document.querySelector(".plan-type-todo")).backgroundColor'),true,'Gym cards have their own colour');
 check(await js('document.querySelector(".plan-type-todo:not(:has(input))").textContent.includes("Permanent list")'),true,'Permanent list has a type label');
 await visit('/Plans/Day?date=2026-11-25','document.querySelector("#plan-edit-empty")?.checkVisibility()');
 check(await js('document.querySelector("#plan-edit-empty").href===document.querySelector("#plan-edit").href'),true,'Empty day plan links to editing the same selected date');
 await visit('/Habits/Log?year=2026&month=11','document.querySelectorAll("[data-cell-habit]").length>3');
 check(await js('document.querySelector(`[data-cell-habit=number][data-date="2026-11-23"] button`).getAttribute("aria-label").startsWith("Read (")'),true,'Earlier cell retains earlier definition name');
 check(await js('document.querySelector(`[data-cell-habit=number][data-date="2026-11-24"] button`).getAttribute("aria-label").startsWith("Pages read (")'),true,'Effective date uses changed name');
 check(await js('[19,20,21,22,23,24].every(day=>document.querySelector(`[data-cell-habit=added][data-date="2026-11-${day}"] button`))'),true,'Late addition accepts today and all five previous days');
 check(await js('!!document.querySelector(`[data-cell-habit=added][data-date="2026-11-18"] button`)'),false,'Before the five day window stays locked');
 await click('[data-cell-habit=added][data-date="2026-11-19"] button');
 await click('.habit-cell-menu [data-value=Y]');
 await until('!document.querySelector(".habit-cell-menu")');
 check(writes.filter(w=>w.path.startsWith('/Habits/Record/')).at(-1).body.date,'2026-11-19','Oldest correction sends the right date');
 check(await js('document.querySelector(`[data-cell-habit=retired][data-date="2026-11-20"]`).textContent'),'—','Retired habit stops at exclusive boundary');
 check(await js('document.querySelector(`[data-cell-habit=retired][data-date="2026-11-19"]`).textContent'),'22:00','Earlier retired-habit record is retained');
 check(await js('document.querySelector(`[data-cell-habit=automatic][data-date="2026-11-23"] button`).title.includes("workout")'),true,'Earlier automatic conditions remain readable');
 check(await js('document.querySelector(`[data-cell-habit=automatic][data-date="2026-11-24"] button`).title.includes("over 20")'),true,'Changed threshold applies from effective date');
 check(await js('document.querySelector("#habit-range").textContent'),'Editable 19–24 Nov','Short editable window');
 check(await js('document.querySelector("#habit-add").hidden && !document.querySelector(".habit-range").open'),true,'View mode hides extra controls and guidance');
 await click('.habit-range summary');
 check(await js('document.querySelector("#habit-edit-window").textContent.includes("Europe/London")'),true,'Time zone remains available');
 await click('.habit-range summary');
 const left=await js('document.querySelector(".habit-layout-toolbar").getBoundingClientRect().left');
 check(await js('document.querySelector(".habit-grid thead th").textContent==="Day" && document.querySelector(".habit-grid thead th:nth-child(2)").textContent.includes("Pages read") && document.querySelector(".habit-grid tbody tr:nth-child(2) th").textContent.startsWith("2")'),true,'Days remain down the side and habits across the top');
 check(await js('document.querySelector("[data-cell-habit=outside]").textContent==="\u2014" && !document.querySelector("#habit-manage")'),true,'Inactive habit stays in the existing grid with no management section');
 const edges=await js('Array.from(document.querySelectorAll(".habit-grid thead th"),c=>c.getBoundingClientRect().left)');
 await click('[data-cell-habit=number][data-date="2026-11-24"] button');
 await input('.habit-cell-input','-12.25');
 check(await js('Array.from(document.querySelectorAll(".habit-grid thead th"),c=>c.getBoundingClientRect().left)'),edges,'Numeric input keeps all column edges fixed');
 await js('document.querySelector(".habit-cell-input").dispatchEvent(new KeyboardEvent("keydown",{key:"Escape",bubbles:true}))');
 await click('[data-habit-view=day]');await input('#habit-day-date','2026-11-23');
 check(await js('Math.abs(document.querySelector(".habit-layout-toolbar").getBoundingClientRect().left-'+left+')<=1'),true,'Day and month toolbar alignment');
 check(await js('document.querySelector(".habit-day-card h2").textContent'),'Read','Day view shows date-specific title');
 await click('#habit-edit');await click('[data-habit=number]');await until('document.querySelector("#habit-effective-date")');
 check(await js('document.querySelector("#habit-effective-date").min'),'2026-11-24','Definition edits cannot start before local today');
 check(await js('document.querySelector("#habit-effective-date").max'),'2026-11-30','Definition change stays within selected month');
 await input('#habit-name','Pending only');check(writes.filter(r=>r.path==='/Habits/Save').length,0,'Definition changes wait for explicit Save');
 await js('document.querySelector("#habit-name").value="Pages read";document.querySelector("#habit-dialog [data-cancel]").click()');
 await until('!document.querySelector("#habit-dialog").open');
 await js('(()=>{const d=document.createElement("dialog");d.id="help-test";d.innerHTML="<button data-planner-help=single>?</button>";document.body.append(d);d.showModal();})()');await until('document.querySelector("#help-test button").dataset.helpReady');await js('document.querySelector("#help-test button").focus()');
 check(await js('document.getElementById(document.querySelector("#help-test button").getAttribute("aria-describedby")).parentElement.id'),'help-test','Modal help remains in the dialog top layer');
 await cdp('Emulation.setDeviceMetricsOverride',{width:390,height:844,deviceScaleFactor:1,mobile:true});
 check(await js('document.documentElement.scrollWidth<=innerWidth'),true,'Mobile help stays within viewport');
 await js('document.querySelector("#help-test").close()');
 await click('[data-habit-view=month]');
 check(await js('document.documentElement.scrollWidth<=innerWidth'),true,'Month grid stays within the phone viewport');
 check(await js('document.querySelector("#habit-legend").textContent.includes("\u2014 Not tracked")'),true,'Bottom legend explains the muted dash');
 await click('[data-habit=blah]');await until('document.querySelector("#habit-remove")?.textContent==="Delete habit"');
 await pointerClick('#habit-remove');await until('document.querySelector(".entry-dialog[open] h2")?.textContent==="Delete this habit?"');
 await pointerClick('.entry-dialog [data-entry-close]');
 check(await js('document.querySelector("#habit-dialog").open'),true,'Cancelling deletion returns to the habit editor');
 await pointerClick('#habit-remove');await pointerClick('.entry-dialog [type=submit]');
 await until('!document.querySelector("[data-habit=blah]")');
 check(writes.find(r=>r.path==='/Habits/Save').body.deleteUnusedHabitId,'blah','Unused retired habit is permanently deleted');
 await click('[data-habit=recorded]');await until('document.querySelector("#habit-remove")?.textContent==="Retire habit"');
 await pointerClick('#habit-remove');await until('document.querySelector(".entry-dialog[open] h2")?.textContent==="Retire this habit?"');
 await pointerClick('.entry-dialog [type=submit]');
 await until('!document.querySelector("#habit-dialog").open');
 check(habitPage.book.definitions.find(h=>h.id==='recorded').retiredFrom,'2026-11-24','Recorded habit retires from the chosen date');
 check(habitPage.book.records.find(r=>r.habitId==='recorded').value,'95','Earlier habit value survives retirement');
 await click('#habit-add');await until('document.querySelector("[data-planner-help=automatic].planner-help")');
 check(await js('(()=>{const label=document.querySelector("label[for=habit-auto]").getBoundingClientRect(),help=document.querySelector("[data-planner-help=automatic]").getBoundingClientRect();return help.left>=label.right&&help.top<label.bottom&&help.bottom>label.top;})()'),true,'Automatic habit help sits beside the label on a phone');
 await cdp('Emulation.setDeviceMetricsOverride',{width:320,height:844,deviceScaleFactor:1,mobile:true});
 check(await js('(()=>{const label=document.querySelector("label[for=habit-auto]").getBoundingClientRect(),help=document.querySelector("[data-planner-help=automatic]").getBoundingClientRect();return help.left>=label.right&&help.top<label.bottom&&help.right<=innerWidth;})()'),true,'Automatic habit help stays alongside wrapped text on a narrow phone');
 await cdp('Emulation.setDeviceMetricsOverride',{width:1365,height:1000,deviceScaleFactor:1,mobile:false});
 await click('#habit-dialog [data-cancel]');
 await visit('/Habits/Log?year=2026&month=12','document.querySelector("#habit-import")?.checkVisibility()');
 await click('#habit-import');await until('document.querySelector("#habit-source-preview [data-earlier]")');
 check(await js('[...document.querySelectorAll("#habit-source-preview li")].map(el=>el.firstChild.textContent.trim())'),['Pages','Walk'],'Unlogged habits are visible in a new month preview');
 await click('[data-earlier]');await click('#habit-use-setup');await until('!document.querySelector("#habit-dialog").open');
 check(writes.filter(w=>w.path==='/Habits/Save'&&w.body.importMonthId).at(-1).body.importEarlierHabitIds,['early'],'Earlier habits are included on request');
 await visit('/Routines/Details/3','document.querySelector("[data-edit-routine-empty]")');
 await cdp('DOM.enable');await cdp('CSS.enable');
 const {root:navDocument}=await cdp('DOM.getDocument');
 for(const selector of ['a.nav-link[href="/Plans/Day"]','.nav-link.dropdown-toggle','#todos-nav > .nav-link','#workouts-nav > .nav-link']){
  const {nodeId}=await cdp('DOM.querySelector',{nodeId:navDocument.nodeId,selector});
  await cdp('CSS.forcePseudoState',{nodeId,forcedPseudoClasses:['hover']});
  check(await js(`parseFloat(getComputedStyle(document.querySelector(${JSON.stringify(selector)})).borderTopLeftRadius)>0`),true,'Rounded hover background for '+selector);
  await cdp('CSS.forcePseudoState',{nodeId,forcedPseudoClasses:[]});
 }
 await pointerClick('[data-edit-routine-empty]');
 await until('location.pathname==="/Drafts/Edit"&&document.querySelector("#draft-name")');
 check(await js('document.querySelector("#draft-content h1").textContent'),'New gym routine','Empty routine action opens its edit draft');
 check(await js('document.querySelector("#draft-status").hidden && !document.querySelector("#draft-content").textContent.includes("Routine name")'),true,'Routine draft removes duplicate title and initial status copy');
 await pointerClick('.draft-heading .root-menu-trigger');
 await pointerClick('.draft-heading .dropdown-item');
 check(await js('document.activeElement.id'), 'draft-name','Draft menu Rename focuses the title field');
 await js('document.querySelector("#draft-name").blur()');
 await pointerClick('.draft-heading .editable-title');
 check(await js('document.activeElement.id'),'draft-name','Draft title still opens inline rename');
 await js('document.querySelector("#draft-name").blur()');
 await pointerClick('.draft-heading .root-menu-trigger');
 await pointerClick('.draft-heading .delete-action');
 await until('!!document.querySelector(".entry-dialog[open] #history-scope")');
 await pointerClick('.entry-dialog [data-entry-close]');
 check([...rows.values()].find(r=>r.kind==='R'&&r.sourceId===3).state,'Open','Cancel keeps the routine draft open');
 await pointerClick('.draft-heading .root-menu-trigger');
 await pointerClick('.draft-heading .delete-action');
 await until('!!document.querySelector(".entry-dialog[open] #history-scope")');
 await pointerClick('.entry-dialog [type=submit]');
 await until('location.pathname==="/Routines/Search"');
 check([...rows.values()].find(r=>r.kind==='R'&&r.sourceId===3).state,'Discarded','Retirement submits the matching draft and version');
 await visit('/Todos/Details/3','document.querySelector("#todo-edit-empty")');
 await pointerClick('#todo-edit-empty');
 await until('location.pathname==="/Drafts/Edit"&&document.querySelector("#draft-name")');
 check(await js('document.querySelector("#draft-content h1").textContent'),'Reading list','Empty list action opens its edit draft');
 await freshDraft();
 // Separate same-origin browsing contexts exercise real storage events.
 await js('(()=>{const f=document.createElement("iframe");f.id="other";f.src="/Drafts/Edit?kind=R&sourceId=67";document.body.append(f)})()');
 await until('document.querySelector("#other").contentDocument.querySelector("#draft-name")');
 await click('[data-draft-key=r11] .draft-copy');
 await until('document.querySelector("#other").contentDocument.querySelector("[data-paste]:not([hidden])")');
 await js('document.querySelector("#other").contentDocument.querySelector("#draft-content > .draft-node-actions [data-paste]").click()');
 await until('document.querySelector("#other").contentDocument.querySelector("#draft-status").textContent.startsWith("Draft saved")');
 const pasted=[...rows.values()].find(r=>r.sourceId===67).working.nodes.at(-1);
 check(pasted.title,'Prepare','Copied container appears in another open routine');
 check(pasted.key!=='r11'&&pasted.children[0].key!=='c12'&&pasted.children[0].title==='Keys',true,'Paste gives nested steps independent identities');
 await click('[data-clear-copy]');
 await until('document.querySelector("#other").contentDocument.querySelector("[data-paste]").hidden');
 await js('document.querySelector("#other").remove()');
 await input('#draft-time-c12','07:20');
 check(await js('document.querySelector("#draft-time-r11").value'),'07:20','Container inherits the time of its first timed step');
 await input('#draft-time-r11','08:35');
 check(await js('document.querySelector("#draft-time-c12").value'),'08:35','Moving a container moves its child');
 check(await js('document.querySelector("#draft-time-r10").value'),'','Untimed sibling remains untimed');
 await until('document.querySelector("#draft-status").textContent.startsWith("Draft saved")');
 await freshDraft();
 check(await js('document.querySelector("#draft-day-r10").selectedOptions[0].textContent'),'Same day','Routine timing shows Same day directly on the card');
 check(await js('document.querySelector("#draft-time-r10").checkVisibility()'),true,'Routine timing is visible without a disclosure');
 check(await js('document.querySelector("[data-draft-key=r10] .drag-handle").tabIndex'),-1,'The pointer grip stays outside keyboard tab order');
 check(await js('Math.abs(document.querySelector("[data-draft-key=r10]").getBoundingClientRect().height-document.querySelector("#draft-content > .draft-node-actions .draft-add-card").getBoundingClientRect().height)<1'),true,'Routine insertion card matches a resting step');
 await input('#draft-day-r10','2');await input('#draft-time-r10','09:00');
 await until('document.querySelector("#draft-status").textContent.startsWith("Draft saved")');
 check([...rows.values()][0].working.nodes[0].start,1980,'Next-day timing keeps the day offset in the draft');
 await input('#draft-time-r10','');
 check(await js('document.querySelector("[data-draft-key=r10] .draft-time-hint").textContent'),'Any time','Cleared time is visibly labelled Any time');
 await pointerClick('[data-draft-key=r10] [data-move="1"]');
 check(await js('document.activeElement.closest("[data-draft-key]").dataset.draftKey'),'r10','Keyboard movement retains focus on the moved card');
 check(await js('document.querySelector("#draft-announcement").textContent.includes("2 of 2")'),true,'Movement announces the new position');
 // Exercise actual grip-only dragging, with independent sibling lists for nested cards.
 const dragPoints=await js('(()=>{const grip=document.querySelector("[data-draft-key=r10] .drag-handle").getBoundingClientRect(),target=document.querySelector("[data-draft-key=r11]").getBoundingClientRect();return {x:grip.left+grip.width/2,y:grip.top+grip.height/2,end:target.top+1};})()');
 await cdp('Input.dispatchMouseEvent',{type:'mousePressed',button:'left',clickCount:1,x:dragPoints.x,y:dragPoints.y});
 await cdp('Input.dispatchMouseEvent',{type:'mouseMoved',button:'left',buttons:1,x:dragPoints.x,y:dragPoints.end});
 await cdp('Input.dispatchMouseEvent',{type:'mouseReleased',button:'left',clickCount:1,x:dragPoints.x,y:dragPoints.end});
 check(await js('document.querySelector("#draft-content > .draft-rows > article").dataset.draftKey'),'r10','Grip drag reorders the correct sibling card');
 check(await js('document.querySelector("[data-draft-key=r11] [data-draft-key=c12]")!==null'),true,'Nested children stay attached during parent reordering');
 await input('#draft-title-r10','A long routine step title that wraps above its timing controls');
 for(const width of [1365,768,390,320]){
  await cdp('Emulation.setDeviceMetricsOverride',{width,height:1000,deviceScaleFactor:1,mobile:width<600});
  check(await js('document.documentElement.scrollWidth<=innerWidth'),true,'Routine cards fit at '+width+'px');
  check(await js('[...document.querySelectorAll(".draft-node-heading")].every(heading=>{const card=heading.parentElement.getBoundingClientRect(),actions=heading.querySelector(".draft-node-actions").getBoundingClientRect();return actions.right<=card.right&&actions.left>=card.left;})'),true,'Card action groups stay inside their cards at '+width+'px');
  check(await js('document.querySelector("#draft-title-r10").scrollHeight<=document.querySelector("#draft-title-r10").clientHeight+1'),true,'Long step text stays visible at '+width+'px');
 }
 await cdp('Emulation.setDeviceMetricsOverride',{width:1365,height:1000,deviceScaleFactor:1,mobile:false});
 await pointerClick('#draft-content > .draft-node-actions [data-add-link]');
 await until('document.querySelector(".entry-dialog #draft-reference-results input")');
 check(await js('document.querySelector(".entry-dialog h2").textContent'),'Add linked routine','Nested links name the draft operation');
 check(await js('document.querySelector(".linked-routine-choice small").textContent'),'Regular routine','Routine choices retain their type label');
 await pointerClick('.linked-routine-choice input');
 await pointerClick('.entry-dialog [data-entry-close]');
 check(await js('document.activeElement.matches("[data-add-link]")'),true,'Cancelling nested link selection restores focus');
 check(await js('document.querySelectorAll("#draft-content > .draft-rows > article").length'),2,'Cancelling a selected routine leaves the draft unchanged');
 referenceFailure=true;await pointerClick('#draft-content > .draft-node-actions [data-add-link]');
 await until('document.querySelector("#draft-reference-status").textContent.includes("failure")');
 referenceFailure=false;await pointerClick('.linked-routine-search button');
 await until('document.querySelector(".linked-routine-choice input")');
 await pointerClick('.linked-routine-choice input');await pointerClick('.entry-dialog [data-link]');
 await until('!document.querySelector(".entry-dialog").open');
 await until('document.activeElement.matches("[data-add-link]")');
 check(await js('document.activeElement.matches("[data-add-link]")'),true,'Adding a nested link restores focus after the cards rerender');
 check(await js('document.querySelector(".draft-linked-title").textContent'),'Morning stretch','Added reference keeps its routine title');
 await until('document.querySelector("#draft-status").textContent.startsWith("Draft saved")');
 check([...rows.values()][0].working.nodes.at(-1).referenceId,4,'Nested reference is staged in the private draft');
 check(active.nodes.length,2,'Adding a linked routine leaves active content unchanged until publication');
 await pointerClick('[aria-label="Remove link Morning stretch"]');
 await js('window.__draftClosed=new Promise(resolve=>document.querySelector("#draft-confirm").addEventListener("close",()=>resolve(true),{once:true}));true');
 await pointerClick('#draft-confirm button[value=cancel]');
 await js('window.__draftClosed');
 check(await js('document.querySelector(".draft-linked-title").textContent'),'Morning stretch','Keep editing retains the linked routine');
 await pointerClick('[aria-label="Remove link Morning stretch"]');
 await pointerClick('#draft-confirm button[value=accept]');
 await until('!document.querySelector(".draft-linked-title")');
 check(await js('document.querySelector(".draft-linked-title")'),null,'Confirmed removal removes the nested link');
 await pointerClick('[data-draft-key=c12] .draft-remove');
 await pointerClick('#draft-confirm button[value=accept]');
 await until('!document.querySelector("[data-draft-key=c12]")');
 check(await js('document.activeElement.matches("[data-add-item]")&&document.activeElement.closest("[data-draft-key]").dataset.draftKey==="r11"'),true,'Removing the last nested item focuses its own container Add control');
 await visit('/Todos/Details/3','document.querySelector("[data-todo-title]")');
 await js('PlannerSchedule.open("E",3)');
 await until('document.querySelector(".entry-dialog [data-schedule=rows] input[type=time]")');
 check(await js('document.querySelector(".entry-dialog h2").textContent'),'Edit schedule','Permanent-list links use the schedule dialog');
 const originalLinks=structuredClone(assignment.dates);
 await input('[data-link-date="2026-11-25"] input[type=time]','11:30');
 check(await js(`document.querySelector('[data-link-date="2026-11-25"] [data-remove-link]').getAttribute("aria-label").includes("11:30")`),true,'Date removal label includes the changed time');
 await pointerClick('[data-link-date="2026-11-25"] [data-remove-link]');
 check(await js('document.querySelectorAll("[data-schedule=rows] tr").length'),1,'Removing an independent reminder retains the other date');
 check(assignment.dates,originalLinks,'Reminder changes wait for explicit Save');
 await pointerClick('.entry-dialog [data-entry-close]');
 await until('document.querySelector(".entry-dialog h2").textContent==="Discard unsaved changes?"');
 await pointerClick('.entry-dialog [data-entry-close]');
 check(await js('document.querySelectorAll("[data-schedule=rows] tr").length'),1,'Keep editing preserves staged reminder links');
 scheduleFailure=true;await pointerClick('.entry-dialog [type=submit]');
 await until('document.querySelector(".entry-dialog .dialog-error").textContent.includes("failure")');
 check(await js('document.querySelector(".entry-dialog").open'),true,'Schedule validation failure keeps the staged links available');
 scheduleFailure=false;await pointerClick('.entry-dialog [type=submit]');
 await until('!document.querySelector(".entry-dialog").open');
 check(assignment.dates.map(link=>link.date),['2026-11-26'],'Saving removes exactly the selected reminder');
 await js('PlannerSchedule.open("E",3)');await until('document.querySelector("[data-schedule=rows] tr")');
 for(const width of [390,320]){
  await cdp('Emulation.setDeviceMetricsOverride',{width,height:844,deviceScaleFactor:1,mobile:true});
  check(await js('document.documentElement.scrollWidth<=innerWidth&&document.querySelector(".entry-dialog").scrollWidth<=document.querySelector(".entry-dialog").clientWidth'),true,'Reminder rows fit at '+width+'px');
  check(await js('(()=>{const button=document.querySelector("[data-remove-link]").getBoundingClientRect(),dialog=document.querySelector(".entry-dialog").getBoundingClientRect();return button.right<=dialog.right&&button.left>=dialog.left;})()'),true,'Reminder removal stays reachable at '+width+'px');
 }
 await pointerClick('.entry-dialog [data-entry-close]');
 await cdp('Emulation.setDeviceMetricsOverride',{width:1365,height:1000,deviceScaleFactor:1,mobile:false});
 await visit('/Plans/Day','document.querySelector(".plan-card-action")');
 check(await js('[...document.querySelectorAll(".plan-card-action")].map(element=>element.textContent.trim())'),['Open list ›','Open workout ›'],'Reminder cards clearly label what they open');
 check(await js('document.querySelectorAll(".plan-card-check").length'),1,'Only actionable checkboxes occupy a checkbox column');
 for(const width of [390,320]){
  await cdp('Emulation.setDeviceMetricsOverride',{width,height:1000,deviceScaleFactor:1,mobile:true});
  check(await js('document.documentElement.scrollWidth<=innerWidth&&[...document.querySelectorAll(".plan-card-action")].every(action=>{const card=action.closest("article").getBoundingClientRect(),bounds=action.getBoundingClientRect();return bounds.right<=card.right&&bounds.left>=card.left;})'),true,'Day Plan actions fit at '+width+'px');
 }
 await cdp('Emulation.setDeviceMetricsOverride',{width:1365,height:1000,deviceScaleFactor:1,mobile:false});
 await pointerClick('[data-open-workout]');
 await until('location.pathname==="/Workouts/Log/1"&&document.querySelector("#workout-title")');
 check(await js('new URLSearchParams(location.search).get("returnUrl").startsWith("/Plans/Day")'),true,'Workout cards retain their Day Plan return context');
 await visit('/Drafts/Edit?kind=E&type=O','document.querySelector(".draft-add-todo")');
 await pointerClick('.draft-add-todo');
 const timedListKey=await js('document.querySelector("[data-draft-key]").dataset.draftKey');
 await input('#draft-title-'+timedListKey,'Pack a bottle and a spare towel');
 await input('#draft-day-'+timedListKey,'2');
 await input('#draft-time-'+timedListKey,'07:15');
 await until('document.querySelector("#draft-status").textContent.startsWith("Draft saved")');
 check([...rows.values()].find(row=>row.kind==='E'&&row.working.type==='O').working.nodes[0].start,1875,'A timed list keeps its next-day clock when saving');
 await reload('document.querySelector("[data-draft-key] textarea")');
 check(await js('document.querySelector("[data-draft-key] textarea").value'),'Pack a bottle and a spare towel','List text survives reload through the normal draft entry point');
 await visit('/Drafts/Edit?kind=R&sourceId=3','document.querySelector(".draft-add-card")');
 await pointerClick('.draft-add-card');
 const exerciseKey=await js('document.querySelector("[data-draft-key]").dataset.draftKey');
 await input('#draft-title-'+exerciseKey,'Lateral raises');await input('#draft-weight-'+exerciseKey,'6.1');
 await input('#draft-sets-'+exerciseKey,'3');await input('#draft-rest-'+exerciseKey,'180');
 await until('document.querySelector("#draft-status").textContent.startsWith("Draft saved")');
 check([...rows.values()].find(row=>row.kind==='R'&&row.sourceId===3).working.nodes[0].weight,6.1,'Exercise cards retain their settings');
 check(await js('document.querySelector(".draft-time-fields")'),null,'Exercise cards use weight, sets and rest controls');
 await visit('/Drafts/Edit?kind=E&type=P','document.querySelector(".draft-add-todo")');
 await pointerClick('.draft-add-todo');
 const permanentKey=await js('document.querySelector("[data-draft-key]").dataset.draftKey');
 await input('#draft-title-'+permanentKey,'Touch reorder first');
 await pointerClick('.draft-add-todo');
 const secondKey=await js('document.querySelectorAll("#draft-content > .draft-rows > article")[1].dataset.draftKey');
 await input('#draft-title-'+secondKey,'Touch reorder second');
 check(await js('document.querySelector(".draft-time-fields")'),null,'Permanent lists retain ordering without planned times');
 await cdp('Emulation.setDeviceMetricsOverride',{width:390,height:1000,deviceScaleFactor:1,mobile:true});
 await cdp('Emulation.setTouchEmulationEnabled',{enabled:true});
 await js('document.querySelector("#draft-content > .draft-rows").scrollIntoView({block:"start",behavior:"instant"})');
 const touchPoints=await js('(()=>{const rows=document.querySelectorAll("#draft-content > .draft-rows > article"),grip=rows[0].querySelector(".drag-handle").getBoundingClientRect(),target=rows[1].getBoundingClientRect();return {x:grip.left+grip.width/2,y:grip.top+grip.height/2,end:target.bottom-1};})()');
 await cdp('Input.dispatchTouchEvent',{type:'touchStart',touchPoints:[{x:touchPoints.x,y:touchPoints.y}]});
 await cdp('Input.dispatchTouchEvent',{type:'touchMove',touchPoints:[{x:touchPoints.x,y:touchPoints.end}]});
 await cdp('Input.dispatchTouchEvent',{type:'touchEnd',touchPoints:[]});
 await until('document.querySelector("#draft-content > .draft-rows > article").dataset.draftKey==='+JSON.stringify(secondKey));
 check(await js('document.querySelector("#draft-content > .draft-rows > article").dataset.draftKey'),secondKey,'Touch grip reorders list siblings');
 check(await js('document.querySelector(".plan-drop-line")'),null,'A touch drop clears its insertion marker');
 await cdp('Emulation.setTouchEmulationEnabled',{enabled:false});

 await cdp('Emulation.setDeviceMetricsOverride',{width:1365,height:1000,deviceScaleFactor:1,mobile:false});
 for(const [route,selector,total] of [['Routines','#library-more',24],['Todos','#todo-search-pages',13]]){
  await visit('/'+route+'/Search?library=true','document.querySelectorAll(".library-grid a").length===12');
  for(const [width,count] of [[390,1],[760,2],[1024,3],[1365,4]]){
   await cdp('Emulation.setDeviceMetricsOverride',{width,height:1000,deviceScaleFactor:1,mobile:false});
   check(await js('getComputedStyle(document.querySelector(".library-grid")).gridTemplateColumns.split(" ").length'),count,route+' grid at '+width);
  }
  await click(selector+' button');
  await until('document.querySelectorAll(".library-grid a").length==='+total);
  check(await js('document.querySelector("'+selector+'").hidden'),true,route+' appends and hides Load more at end');
  const searchField=route==='Routines'?'#Name':'#todo-search-name';
  await js('document.querySelector("'+searchField+'").focus()');
  await input(searchField,'first');await input(searchField,'latest');
  await until('location.search.includes("latest")');
  check(await js('document.activeElement.id'),searchField.slice(1),route+' live search keeps focus');
  check(await js('document.querySelectorAll(".library-grid a").length'),route==='Routines'?12:0,route+' restarts at first page');

 }
 await cdp('Emulation.setDeviceMetricsOverride',{width:1280,height:720,deviceScaleFactor:1,mobile:false});
 await visit('/Workouts/Previous?kind=strength','document.querySelectorAll(".session-history-table tbody tr").length===10');
 const leftHistory=await js('document.querySelector(".workout-history-heading").getBoundingClientRect().left');
 await click('#history-pages .page-item:last-child button');
 await until('document.querySelectorAll(".session-history-table tbody tr").length===1');
 check(await js('document.querySelector(".workout-history-heading").getBoundingClientRect().left'),leftHistory,'Shorter history pages stay aligned');
 for(const width of [320,390,768,1024]){
  await cdp('Emulation.setDeviceMetricsOverride',{width,height:900,deviceScaleFactor:1,mobile:true});
  check(await js('document.documentElement.scrollWidth<=innerWidth+1 && document.querySelector(".session-history-scroll").scrollWidth<=document.querySelector(".session-history-scroll").clientWidth+1'),true,'Long training names wrap at '+width);
  if(width===320)await screenshot('history-phone');
 }
 await cdp('Emulation.setDeviceMetricsOverride',{width:1365,height:1000,deviceScaleFactor:1,mobile:false});
 await js('localStorage.removeItem("planner.schedule.history-estimates.v1")');
 await visit('/Schedule','document.querySelectorAll("#calendar-grid .calendar-day").length===42&&document.querySelector(".calendar-entry-chip")');
 const colours=await js(`(()=>{
  const holder=document.body.appendChild(document.createElement('div'));
  const groups=[
   ['routine-card routine-card--regular','routine-chip regular','plan-card plan-type-routine'],
   ['routine-card routine-card--gym','routine-chip gym','plan-card plan-type-gym'],
   ['todo-card todo-card-S','day-entry-card type-S','calendar-entry-chip type-T','plan-card plan-type-todo plan-type-single'],
   ['todo-card todo-card-O','day-entry-card type-R','calendar-entry-chip type-O','plan-card plan-type-todo plan-type-list'],
   ['todo-card todo-card-P','day-entry-card type-P','calendar-entry-chip type-P','plan-card plan-type-todo plan-type-permanent'],
   ['day-entry-card type-A','calendar-entry-chip type-A','plan-card plan-type-event']
  ].map(group=>group.map(cls=>{
   const el=holder.appendChild(document.createElement('div'));el.className=cls;
   const style=getComputedStyle(el);return [style.backgroundColor,style.borderLeftColor];
  }));
  holder.remove();return groups;
 })()`);
 for(const group of colours)for(const colour of group.slice(1))check(colour,group[0],'Plan colours match across views');
 for(const index of [0,1])check(new Set(colours.map(group=>group[0][index])).size,6,'Six distinct plan colours');
 const cells=await js(`[...document.querySelectorAll("#calendar-grid .calendar-day")].map(cell=>({
  plans:cell.querySelectorAll(".routine-chip,.calendar-entry-chip").length,
  more:cell.querySelector(".more-routines")?.textContent||"",height:cell.getBoundingClientRect().height,
  label:cell.getAttribute("aria-label")
 }))`);
 check(cells.slice(0,7).map(cell=>cell.plans),[3,3,3,3,2,0,3],'Routines and other entries share three calendar slots');
 check(cells.slice(0,4).map(cell=>cell.more),['+ 3 more plans','+ 2 more plans','+ 3 more plans','+ 2 more plans'],'One overflow count includes all hidden kinds');
 check(cells[2].label.includes('6 plans'),true,'Accessible day labels retain the full plan count');
 check(Math.max(...cells.map(cell=>cell.height))-Math.min(...cells.map(cell=>cell.height))<1.5,true,'Busy first week, today and bank holidays use equal-height rows');
 await screenshot('calendar-desktop');
 for(const group of ['todos','A']){
  await click('[data-manage-entries="'+group+'"]');
  await until('document.querySelector(".entry-manager-list")?.textContent.includes("scheduled")');
  check(await js('document.querySelector(".entry-dialog").offsetHeight<440'),true,'Short empty manager for '+group);
  check(await js('document.querySelector(".entry-manager-actions .btn-primary").textContent.startsWith("+ Add existing")'),true,'Existing item is primary for '+group);
  check(await js('document.querySelector(".entry-manager-pages").hidden && document.querySelector("[data-entry-manager-search]").hidden'),true,'No filler pagination or empty search');
  await click('.entry-dialog .btn-close');
 }
 await click('#manage-routines');
 check(await js('getComputedStyle([...document.querySelectorAll(".managed-routine")].at(-1)).borderBottomWidth'),'0px','Only footer draws the divider after routines');
 await click('[data-edit-rule="1"]');
 await until('document.querySelector("[data-schedule=repeat]")');
 await click('[data-open=alerts]');
 await until('document.querySelector(".plan-reminder [data-mode]")');
 for(const width of [1365,320]){
  await cdp('Emulation.setDeviceMetricsOverride',{width,height:900,deviceScaleFactor:1,mobile:width<500});
  check(await js('[...document.querySelectorAll(".plan-reminder .reminder-scope label")].every(l=>l.offsetWidth>=150&&l.offsetHeight<100)'),true,'Reminder fields have room at '+width);
  check(await js('document.querySelector(".plan-reminder").scrollWidth<=document.querySelector(".plan-reminder").clientWidth+1'),true,'No horizontal reminder overflow at '+width);
 }
 await cdp('Emulation.setDeviceMetricsOverride',{width:1365,height:900,deviceScaleFactor:1,mobile:false});
 await input('.plan-reminder [data-when] select','clock');
 await input('.plan-reminder [data-when] input[type=time]','08:15');
 const beforeDone=writes.length;
 await click('[data-schedule=alertsDone]');
 check(writes.length,beforeDone,'Done stages reminder changes without a write');
 await click('[data-open=clocks]');await input('[data-schedule=time]','09:45');await click('[data-schedule=clocksDone]');
 await click('.entry-dialog [type=submit]');
 await until('!document.querySelector(".entry-dialog").open');
 check(writes.filter(w=>w.path==='/Plans/SaveAssignment').at(-1).body.schedule.time,'09:45','One save commits schedule before staged reminders');
 check(writes.at(-1).body,{action:'save',kind:'R',id:1,target:context.today,date:null,future:false,mode:'whole',time:'08:15:00',before:null},'Final save applies the staged reminder');
 await js('PlannerReminders.afterSave("R",1,true,()=>{})');
 await until('document.querySelector(".plan-reminder [data-save]")');
 await input('.plan-reminder [data-mode]','timed');
 await click('.plan-reminder [data-start]');
 await click('.plan-reminder [data-preview]');
 await until('document.querySelector(".plan-reminder [data-results]").textContent.includes("Breakfast, Tea")');
 await js('document.querySelector(".plan-reminder [data-results]").scrollIntoView({block:"end"})');
 await screenshot('reminder-preview');
 check(writes.at(-1).body.includeStart && writes.at(-1).body.before===0,true,'Preview groups a coinciding start and timed items');
 await input('.plan-reminder [data-when] select','custom');
 await input('.plan-reminder [data-when] input[inputmode]','12');
 await click('.plan-reminder [data-save]');
 await until('document.querySelector(".plan-reminder [role=status]").textContent.includes("saved")');
 check(writes.at(-1).body.before,12,'Custom advance on every timed item');
 await input('.plan-reminder [data-scope]','one');
 await input('.plan-reminder [data-mode]','selected');
 await click('.plan-reminder summary input');
 check(await js('document.querySelectorAll(".reminder-row input:checked").length'),2,'Select nested items together');
 await click('.plan-reminder [data-picker] > .reminder-row input');
 await click('.plan-reminder [data-save]');
 check(await js('document.querySelector(".plan-reminder [role=status]").textContent.includes("specific time")'),true,'Require a clock for immediately-after items');
 await input('.plan-reminder [data-picker] > .reminder-row input[type=time]','11:20');
 await click('.plan-reminder [data-save]');
 await until('document.querySelector(".plan-reminder [role=status]").textContent.includes("saved")');
 check(writes.at(-1).body.items.map(i=>[i.path,i.time]),[['root/r1/a',null],['root/r1/b',null],['root/c','11:20:00']],'Selected item timings use placement keys');
 check(writes.at(-1).body.date,context.today,'Single occurrence reminder');
 check(await js('document.querySelector(".plan-reminder").scrollWidth<=document.querySelector(".plan-reminder").clientWidth+1'),true,'Selected reminders fit inside the schedule editor');
 await cdp('Emulation.setDeviceMetricsOverride',{width:360,height:840,deviceScaleFactor:1,mobile:true});
 await js('document.querySelector(".plan-reminder [data-mode]").scrollIntoView({block:"start"})');
 check(await js('document.querySelector(".entry-dialog").scrollWidth<=document.querySelector(".entry-dialog").clientWidth+1 && document.querySelector(".plan-reminder").scrollWidth<=document.querySelector(".plan-reminder").clientWidth+1'),true,'Nested selected reminders fit at phone width');
 await screenshot('reminder-items-phone');
 await cdp('Emulation.setDeviceMetricsOverride',{width:1365,height:1000,deviceScaleFactor:1,mobile:false});
 await click('.plan-reminder [data-reset]');
 await until('document.querySelector(".plan-reminder [role=status]").textContent.includes("saved")');
 check(writes.at(-1).body.action,"inherit","Restore inherited reminder settings");
 await input('.plan-reminder [data-scope]','future');
 await input('.plan-reminder [data-mode]','timed');
 await click('.plan-reminder [data-save]');
 await until('document.querySelector(".plan-reminder [role=status]").textContent.includes("saved")');
 check([writes.at(-1).body.future,writes.at(-1).body.date],[true,context.today],"Reminder series starts at chosen occurrence");
 check(await js('typeof PlannerSchedule.reload + "/" + typeof PlannerSchedule.open'), 'function/function', 'Calendar retains both refresh and shared schedule editor');
 await js('PlannerEntries.close()');
 await click('#manage-routines');await click('#add-scheduled-routine');await until('document.querySelector("[data-pick]")');
 await click('[data-pick="1"]');await until('document.querySelector("[data-schedule=repeat]")');
 check(await js('!!document.querySelector("[data-schedule=repeat]")'),true,'Choosing an existing routine opens its schedule editor');
 await js('PlannerEntries.close()');
 await cdp('Emulation.setDeviceMetricsOverride',{width:390,height:844,deviceScaleFactor:1,mobile:true});
 check(await js('document.documentElement.scrollWidth<=innerWidth+1'),true,'The compact calendar fits a phone');
 await until('document.querySelectorAll(".calendar-day .compact-count").length>=3');
 check(await js('document.querySelectorAll(".calendar-day .compact-count")[2].textContent'),'6 plans','Phone counts retain plans hidden by the desktop preview');
 async function checkNavigation(selector,label) {
  for(const width of [320,360,390,460,480,600,768]){
   await cdp('Emulation.setDeviceMetricsOverride',{width,height:844,deviceScaleFactor:1,mobile:true});
   await js('new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r)))');
   const bounds=await js('(()=>{const el=document.querySelector("'+selector+'"),parts=[...el.querySelectorAll(".btn,input,select")].map(x=>x.getBoundingClientRect());return parts.every(r=>r.left>=0&&r.right<=innerWidth+1&&r.width>25&&Math.abs(r.top+r.height/2-parts[0].top-parts[0].height/2)<2) && el.scrollWidth<=el.clientWidth+1})()');
   check(bounds,true,label+' jump controls stay on one line at '+width);
   if(width===320||width===390)await screenshot(label+'-nav-'+width);
  }
 }
 await visit('/Schedule','document.querySelector("#calendar-grid .calendar-day")');
 await input('#chosen-month','9');
 await checkNavigation('#schedule-month-navigation','month');
 check(await js('document.querySelector("#chosen-month").value'),"9","Resizing keeps the selected month");
 await visit('/Plans/Day','document.querySelector(".plan-card")');
 await checkNavigation('#day-plan-app .day-navigation','plan');
 await visit('/Plans/Day?date=2026-11-26','document.querySelector(".plan-type-event")');
 check(await js('document.querySelector(".plan-type-event").textContent.includes("Upcoming")&&document.querySelector(".plan-type-event input").disabled'),true,'Future attendance is upcoming and locked');

 await visit('/Schedule/Day?date='+context.today,'document.querySelector("#toggle-day-work")');
 await checkNavigation('#schedule-day-navigation','edit');
 check(await js('document.querySelector(".day-classification").getBoundingClientRect().bottom<=document.querySelector("#manage-plans-toggle").getBoundingClientRect().top'),true,'For this date precedes Manage plans');
 await cdp('Emulation.setDeviceMetricsOverride',{width:360,height:844,deviceScaleFactor:1,mobile:true});
 for(const group of ['todos','A']){
  await click('[data-manage-entries="'+group+'"]');
  await until('document.querySelectorAll(".entry-manager-row").length===2');
  check(await js('[...document.querySelectorAll(".entry-manager-row")].map(r=>[getComputedStyle(r).borderTopWidth,getComputedStyle(r).borderBottomWidth])'),[['0px','0px'],['1px','0px']],'Divider only between '+group+' rows');
  if(group==='todos')await click('.entry-dialog .btn-close');
 }
 await click('#entry-add-new');
 await until('document.querySelector("[data-schedule=rows] input[type=time]")');
 await input('[data-field=title]','New appointment');
 await input('[data-schedule=rows] input[type=time]','11:00');
 await input('[data-schedule=rows] input[type=time]+input','12:00');
 await click('[data-open=alerts]');await click('[data-after-save]');await click('[data-schedule=alertsDone]');
 await click('.entry-dialog [type=submit]');
 await until('document.querySelector("[data-new-reminders] [data-save]")');
 const firstAppointment=writes.filter(w=>w.path==='/Entries/Save').at(-1).body.definition.assignment.dates[0];
 check([firstAppointment.time,firstAppointment.endTime],['11:00','12:00'],'Date row supplies appointment times');
 check(await js('document.querySelector(".entry-dialog h2").textContent'),'Plan saved','New appointments can open reminders directly after save');
 await click('.entry-dialog [data-entry-close]');
 await until('document.querySelector("[data-schedule-entry]")');
 await click('[data-schedule-entry="8"]');
 await until('document.querySelector("[data-schedule=scope]")');
 check(await js('document.querySelector("[data-schedule=rows] input[type=time]").value'),'10:30','Single appointment uses override time');
 await screenshot('appointment-edit-phone');
 await input('[data-schedule=scope]','series');
 check(await js('document.querySelector("[data-open=rulePage]").checkVisibility() && document.querySelector("[data-open=alerts]").checkVisibility()'),true,'Series offers rule and reminders');
 await input('[data-schedule=scope]','one');
 await click('.entry-dialog [data-entry-close]');
 await until('document.querySelector("[data-schedule-entry]")');
 await click('[data-schedule-entry="8"]');
 await until('document.querySelector("[data-schedule=scope]")');
 await input('[data-schedule=rows] input[type=time]','10:35');
 await click('.entry-dialog [type=submit]');
 await until('document.querySelector("[data-schedule-entry]")');
 check(writes.filter(w=>w.path==='/Plans/SaveAssignment').at(-1).body.schedule.dates[0].time,'10:35','Occurrence uses dated appointment update');
 await click('[data-schedule-entry="8"]');
 await until('document.querySelector("[data-schedule=scope]")');
 await input('[data-schedule=scope]','series');
 await click('[data-open=clocks]');
 await input('[data-schedule=time]','08:45');
 await click('[data-schedule=clocksDone]');
 await click('.entry-dialog [type=submit]');
 await until('document.querySelector("[data-schedule-entry]")');
 check(writes.filter(w=>w.path==='/Plans/SaveAssignment').at(-1).body.schedule.effectiveFrom,context.today,'Appointment series starts on selected day');
 await cdp('Emulation.setDeviceMetricsOverride',{width:390,height:844,deviceScaleFactor:1,mobile:true});
 await visit('/Drafts/Edit?kind=E&type=S','document.querySelector("#draft-name")');
 await input('#draft-name','Remind on save');
 await click('[data-edit-schedule]');
 await until('document.querySelector("[data-after-save]")');
 await click('[data-after-save]');
 await click('.entry-dialog [type=submit]');
 await until('document.querySelector("#draft-status").textContent.startsWith("Draft saved")');
 await click('#draft-publish');
 await until('document.querySelector("[data-new-reminders] [data-save]")');
 check(await js('document.querySelector(".entry-dialog h2").textContent'),'Plan saved','Reminder setup opens for a newly saved draft');
 await click('.entry-dialog [data-entry-close]');
 await until('!document.querySelector(".entry-dialog[open]")');
 estimateFixture=true;
 await visit('/Settings','document.querySelector("#history-estimates")?.dataset.ready === "true"');
 check(await js('document.querySelector("#history-estimates").checked'),false,'Past estimates are opt-in');
 await click('#history-estimates');
 await visit('/Schedule','document.querySelector("#history-estimate-warning") && !document.querySelector("#history-estimate-warning").hidden');
 check(lastEstimateQuery,'true','Explicit estimate request reaches the server');
 check(await js('document.querySelector("#calendar-grid .calendar-day").getAttribute("aria-label").includes("Estimated from current settings")'),true,'Estimated date is labelled for assistive technology');
 check(await js('document.querySelector("#history-estimate-warning").textContent.includes("may differ")'),true,'Estimate warning explains the limitation');
 await visit('/Settings','document.querySelector("#history-estimates") && document.querySelector("#history-estimates").checked');
 check(await js('document.querySelector("#history-estimates").checked'),true,'The preference persists on this browser');
 await click('#history-estimates');
 await visit('/Schedule','document.querySelector("#calendar-grid .calendar-day")');
 check(await js('document.querySelector("#history-estimate-warning").hidden'),true,'Estimates can be hidden again');
 estimateFixture=false;
 const expectedHints={'demo-calendar':'Ideas for the schedule','demo-schedule-day':'Ideas for this day','demo-day-plan':'Ideas for your day','demo-routine-search':'Ideas for routines','demo-routine-detail':'Ideas for this routine','demo-todo-search':'Ideas for to-dos','demo-todo-detail':'Ideas for this to-do','demo-habits':'Ideas for habits','demo-workout':'Ideas for this workout'};
 for(const [name,summary] of Object.entries(expectedHints)){
  const fixture=page(name);check(fixture.includes(summary),true,'Demo page shows its contextual suggestion: '+name);
  check(fixture.includes('data-demo-suggestions') && fixture.includes('d-print-none'),true,'Demo suggestion is print-hidden: '+name);
 }
 for(const name of ['calendar','day-plan','habits','empty-routine','todo-detail','workout','demo-settings'])check(page(name).includes('data-demo-suggestions'),false,'Normal accounts and unrelated pages have no suggestions: '+name);
 hintFixture=true;
 await visit('/Plans/Day','document.querySelector("[data-demo-suggestions]") && document.querySelectorAll(".plan-card").length===3');
 check(await js('document.querySelector("[data-demo-suggestions]").open'),false,'Contextual suggestions start collapsed');
 await pointerClick('[data-demo-suggestions] summary');
 check(await js('document.querySelector("[data-demo-suggestions]").open'),true,'Visitors can open suggestions');
 check(await js('document.querySelector("[data-demo-suggestions] a").getAttribute("href")'),'/Demo/Guide','Suggestions link to the guide');
 check(await js('document.documentElement.scrollWidth<=innerWidth+1'),true,'Open suggestions fit the phone');
 await js('document.querySelector("[data-demo-suggestions] summary").focus()');
 check(await js('document.activeElement.matches("[data-demo-suggestions] summary")'),true,'Suggestion summary accepts keyboard focus');
 await cdp('Input.dispatchKeyEvent',{type:'keyDown',key:' ',code:'Space',windowsVirtualKeyCode:32,text:' ',unmodifiedText:' '});await cdp('Input.dispatchKeyEvent',{type:'keyUp',key:' ',code:'Space',windowsVirtualKeyCode:32});
 await until('!document.querySelector("[data-demo-suggestions]").open');
 check(await js('document.querySelector("[data-demo-suggestions]").open'),false,'Suggestions close with the keyboard');
 hintFixture=false;
 tourFixture=true;
 await visit('/Schedule','document.querySelector("#calendar-today") && window.PlannerDemoTour');
 await js('localStorage.setItem("planner.demo-tour.v1",JSON.stringify({version:1,owner:document.body.dataset.plannerOwner,steps:{}}))');
 await click('#calendar-today');await until('document.querySelector("#day-plan-app") && document.querySelectorAll(".plan-card").length===3');
 check(await js('JSON.parse(localStorage.getItem("planner.demo-tour.v1")).steps.schedule'),'completed','Opening a calendar day completes the schedule activity');
 tourCheckFailure=true;await click('[data-plan-check]');await until('document.querySelector("#plan-error").textContent.includes("rejected")');
 check(await js('JSON.parse(localStorage.getItem("planner.demo-tour.v1")).steps.day ?? null'),null,'A rejected completion is not counted');
 tourCheckFailure=false;await click('[data-plan-check]');await until('JSON.parse(localStorage.getItem("planner.demo-tour.v1")).steps.day==="completed"');
 check(await js('JSON.parse(localStorage.getItem("planner.demo-tour.v1")).steps.day'),'completed','A successful Day Plan check counts');
 await visit('/Habits/Log?year=2026&month=11','document.querySelector("[data-cell-habit=number] button")');
 tourHabitFailure=true;await click('[data-cell-habit=number][data-date="2026-11-24"] button');await input('.habit-cell-input','15');await js('document.querySelector(".habit-cell-input").dispatchEvent(new KeyboardEvent("keydown",{key:"Enter",bubbles:true}))');
 await until('document.body.innerText.includes("Record rejected")');
 check(await js('JSON.parse(localStorage.getItem("planner.demo-tour.v1")).steps.habit ?? null'),null,'A rejected habit value is not counted');
 tourHabitFailure=false;await js('document.querySelector(".habit-cell-input").dispatchEvent(new KeyboardEvent("keydown",{key:"Enter",bubbles:true}))');
 await until('JSON.parse(localStorage.getItem("planner.demo-tour.v1")).steps.habit==="completed"');
 check(await js('JSON.parse(localStorage.getItem("planner.demo-tour.v1")).steps.habit'),'completed','A saved habit value counts');
 await freshDraft();await input('#draft-name','Tour routine');await until('document.querySelector("#draft-status").textContent.startsWith("Draft saved")');
 failPublish=true;await click('#draft-publish');await until('document.querySelector("#draft-error").textContent.includes("source changed")');
 check(await js('JSON.parse(localStorage.getItem("planner.demo-tour.v1")).steps.routine ?? null'),null,'A rejected routine publish is not counted');
 await until('!document.querySelector("#draft-publish").disabled');
 failPublish=false;await click('#draft-publish');await until('document.querySelector("#destination")');
 check(await js('JSON.parse(localStorage.getItem("planner.demo-tour.v1")).steps.routine'),'completed','A published routine edit counts');
 assert.deepEqual(errors,[],'Browser runtime errors');console.log(checks+' browser checks passed across to-do choices, help, drafts, conflicts, habit history and workout removal.');
}
run().then(()=>browser.kill()).catch(e=>{console.error(e);browser.kill();process.exitCode=1;});
