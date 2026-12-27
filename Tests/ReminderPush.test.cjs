const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const script = fs.readFileSync(path.join(__dirname,'../Planner App/wwwroot/planner-push.js'),'utf8');

function worker() {
    const events = {}, messages = [], targets = [];
    const self = {
        addEventListener: (type, callback) => events[type] = callback,
        registration: { showNotification: (title, options) => messages.push({title,...options}) },
        clients: { openWindow: target => targets.push(target) }
    };
    vm.runInNewContext(script,{self});
    return {
        messages,targets,
        push: message => events.push({data:{json:()=>message},waitUntil() {}}),
        click: message => events.notificationclick({notification:{...message,close() {}},waitUntil() {}})
    };
}

test('Visible plan notification opens the matching day',()=>{
    const w = worker();
    w.push({title:'Morning routine',body:'Scheduled for 07:30 today (UK time).',date:'2026-12-26',tag:'routine'});
    assert.equal(w.messages[0].title,'Morning routine');
    assert.match(w.messages[0].body,/07:30/);
    w.click(w.messages[0]);
    assert.equal(w.targets[0],'/Plans/Day?date=2026-12-26');
});
test('Hidden and older payloads use generic text',()=>{
    const w = worker();
    w.push({date:'2026-12-26',tag:'private'});
    assert.equal(w.messages[0].title,'Planner reminder');
    assert.match(w.messages[0].body,/day plan/);
    w.push({date:'invalid'});
    assert.equal(w.messages.length,1);
});
test('Test notifications use fixed text and only open Settings',()=>{
    const w = worker();
    w.push({test:true,title:'ignored',body:'ignored'});
    assert.equal(w.messages[0].title,'Planner test notification');
    assert.match(w.messages[0].body,/working/);
    w.click(w.messages[0]);
    assert.equal(w.targets[0],'/Settings#plan-reminders');
});

test('Item notifications open the scheduled day with one encoded card identifier',()=>{
    const w=worker(), key='R:3:2026-12-25:root/a&date=bad';
    w.push({date:'2026-12-26',tag:'group',key});
    assert.equal(w.messages[0].title,'Planner reminder');
    w.click(w.messages[0]);
    assert.equal(w.targets[0],'/Plans/Day?date=2026-12-26&item='+encodeURIComponent(key));
});
