// Runs the real shared script against two browser stores; the API claim boundary has a C# check.
const test=require('node:test'),assert=require('node:assert/strict'),vm=require('node:vm'),fs=require('node:fs'),path=require('node:path');
const source=fs.readFileSync(path.join(__dirname,'../Planner App/wwwroot/js/site.js'),'utf8');
function storage(values){const store={...values};Object.defineProperties(store,{getItem:{value:k=>store[k]??null},setItem:{value:(k,v)=>store[k]=String(v)},removeItem:{value:k=>delete store[k]}});return store;}
function run(owner,session,local,reauth=false,demo=false){const events={},body={dataset:{plannerOwner:owner,plannerReauth:reauth?"true":"false",plannerDemo:demo?"true":"false"}},state={reloads:0,locations:[]};const context={document:{body,querySelector:()=>null},sessionStorage:session,localStorage:local,navigator:{onLine:true},location:{reload:()=>state.reloads++,assign:where=>state.locations.push(where)},setTimeout,clearTimeout};context.addEventListener=(name,fn)=>events[name]=fn;context.window={addEventListener:context.addEventListener};vm.runInNewContext(source,context);return{events,body,state};}
test('account change clears only planner data in both stores',()=>{const a=storage({'planner.owner':'A','planner.draft':'private',theme:'dark'}),b=storage({'planner.owner':'A','planner.backup':'private',colour:'blue'});run('B',a,b);assert.equal(a['planner.draft'],undefined);assert.equal(b['planner.backup'],undefined);assert.equal(a['planner.owner'],'B');assert.equal(b['planner.owner'],'B');assert.equal(a.theme,'dark');assert.equal(b.colour,'blue');});
test('same account retains its draft and sign-out clears it',()=>{const a=storage({'planner.owner':'A','planner.draft':'kept'}),b=storage({'planner.owner':'A'});run('A',a,b);assert.equal(a['planner.draft'],'kept');run('',a,b);assert.equal(a['planner.draft'],undefined);assert.equal(a['planner.owner'],'signed-out');});
test('cross-tab account switch and restored pages trigger rechecks',()=>{const env=run('A',storage({'planner.owner':'A'}),storage({'planner.owner':'A'}));env.events.storage({key:'planner.owner',newValue:'B'});env.events.pageshow({persisted:true});assert.equal(env.state.reloads,2);});
test('changing DOM marker does not replace the captured account identity',()=>{const env=run('A',storage({'planner.owner':'A'}),storage({'planner.owner':'A'}));env.body.dataset.plannerOwner='B';env.events.storage({key:'planner.owner',newValue:'A'});assert.equal(env.state.reloads,0);env.events.storage({key:'planner.owner',newValue:'B'});assert.equal(env.state.reloads,1);});

test('reauthentication tab preserves the original account drafts without broadcasting sign-out',()=>{
 const session=storage({'planner.owner':'A','planner.draft':'kept'}),local=storage({'planner.owner':'A','planner.backup':'kept'});
 run('',session,local,true);
 assert.equal(session['planner.draft'],'kept');assert.equal(local['planner.owner'],'A');assert.equal(local['planner.backup'],'kept');
});
test('demo reset in another tab opens the fresh day plan and end opens the demo entry',()=>{
 const env=run('A',storage({'planner.owner':'A'}),storage({'planner.owner':'A'}),false,true);
 env.events.storage({key:'planner.owner',newValue:'B'});env.events.storage({key:'planner.owner',newValue:'signed-out'});
 assert.deepEqual(env.state.locations,['/Plans/Day','/Demo?ended=true']);
});
