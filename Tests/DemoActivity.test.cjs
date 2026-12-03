// Exercise the browser's activity boundary independently of database/session persistence.
const test = require('node:test'), assert = require('node:assert/strict'), vm = require('node:vm'), fs = require('node:fs'), path = require('node:path');
test('only trusted input extends a demo; polling never does', async () => {
    const events = {}, intervals = [], requests = [];
    const status = { textContent: '', replaceChildren() {}, append() {} };
    const document = { querySelector: selector => selector === '#demo-session-status' ? status : { value: 'csrf' }, addEventListener: (name, fn) => { events[name] = fn; } };
    const context = { document, Date, setInterval: fn => intervals.push(fn), fetch: async (url, options) => {
        requests.push({ url, options }); return { ok: true, status: 200, json: async () => ({ endsAtUtc: new Date(Date.now() + 600000).toISOString() }) };
    } };
    vm.runInNewContext(fs.readFileSync(path.join(__dirname, '../Planner App/wwwroot/js/demo-session.js'), 'utf8'), context);
    await new Promise(setImmediate);
    assert.equal(requests[0].url, '/Demo/Status'); assert.equal(requests[0].options.method, 'GET');
    events.pointerdown({ isTrusted: false }); await new Promise(setImmediate); assert.equal(requests.length, 1);
    events.keydown({ isTrusted: true }); await new Promise(setImmediate);
    assert.equal(requests[1].url, '/Demo/Activity'); assert.equal(requests[1].options.method, 'POST');
    assert.equal(requests[1].options.headers.RequestVerificationToken, 'csrf');
    events.pointerdown({ isTrusted: true }); await new Promise(setImmediate); assert.equal(requests.length, 2);
    intervals[0](); await new Promise(setImmediate); assert.equal(requests[2].url, '/Demo/Status');
    assert.equal(events.visibilitychange, undefined);
});

function browser(responses) {
    const requests=[],events={},intervals=[],cleared=[],nodes=[];
    const status={textContent:'',replaceChildren(...children){nodes.splice(0,nodes.length,...children);},append(node){nodes.push(node);}};
    const document={querySelector:selector=>selector==='#demo-session-status'?status:{value:'csrf'},addEventListener:(name,fn)=>events[name]=fn,
        createElement:tag=>({tag}),createTextNode:text=>({text})};
    const context={document,Date,setInterval:fn=>{intervals.push(fn);return 1;},clearInterval:id=>cleared.push(id),fetch:async(url,options)=>{
        requests.push({url,options});const next=await(responses.shift()??{status:200});if(next instanceof Error)throw next;
        return{ok:next.status===200,status:next.status,json:async()=>next.data??{endsAtUtc:new Date(Date.now()+600000).toISOString()}};
    }};
    vm.runInNewContext(fs.readFileSync(path.join(__dirname,'../Planner App/wwwroot/js/demo-session.js'),'utf8'),context);
    return{requests,events,intervals,cleared,status,nodes};
}
const settle=()=>new Promise(setImmediate);
test('unavailable status preserves the demo and polling can recover',async()=>{
    const env=browser([{status:503},{status:200}]);await settle();
    assert.match(env.status.textContent,/temporarily unavailable/);assert.equal(env.cleared.length,0);
    env.intervals[0]();await settle();assert.match(env.status.textContent,/private and temporary/);
    assert.equal(env.requests.filter(r=>r.options.method==='POST').length,0);
});
test('failed activity can retry on the next real interaction without waiting for the throttle',async()=>{
    const env=browser([{status:200},{status:503},{status:200}]);await settle();
    env.events.keydown({isTrusted:true});await settle();env.events.keydown({isTrusted:true});await settle();
    assert.equal(env.requests.filter(r=>r.url==='/Demo/Activity').length,2);
});
test('confirmed expiry stops polling and never replays planner writes',async()=>{
    const env=browser([{status:401}]);await settle();
    assert.equal(env.cleared.length,1);assert.equal(env.nodes.find(n=>n.tag==='a').href,'/Demo?expired=true');
    env.events.pointerdown({isTrusted:true});env.intervals[0]();await settle();assert.equal(env.requests.length,1);
});
test('absolute limit warning does not imply that activity can extend the lifetime',async()=>{
    const end=new Date(Date.now()+180000).toISOString();const env=browser([{status:200,data:{endsAtUtc:end,expiresAtUtc:end}}]);await settle();
    assert.match(env.status.textContent,/time limit/);assert.doesNotMatch(env.status.textContent,/stay active/);
});

test('late status or outage replies cannot overwrite a confirmed expiry',async()=>{
    for(const late of [{status:200},{status:503},new Error('Disconnected')]){
        let complete;
        const pending=new Promise(resolve=>{complete=resolve;});
        const env=browser([pending,{status:401}]);
        env.events.keydown({isTrusted:true});await settle();
        assert.equal(env.cleared.length,1);
        complete(late);await settle();
        assert.equal(env.status.textContent,'','No late status or outage message replaces the expiry region');
        assert.equal(env.nodes.find(n=>n.tag==='a').href,'/Demo?expired=true');
        assert.equal(env.requests.length,2,'No expired activity is retried');
    }
});
