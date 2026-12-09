// Shared calendar projection: routines and entries must use one three-plan budget.
const {test}=require('node:test'),assert=require('node:assert/strict'),vm=require('node:vm'),fs=require('node:fs'),path=require('node:path');
const sandbox={window:{},URLSearchParams,Date,Object};
vm.runInNewContext(fs.readFileSync(path.join(__dirname,'../Planner App/wwwroot/js/calendar-navigation.js'),'utf8'),sandbox);
const preview=sandbox.window.PlannerCalendarNavigation.preview;
const routines=n=>Array.from({length:n},(_,id)=>({id,name:'Routine '+id,typeCode:'Regular'}));
const entries=n=>Array.from({length:n},(_,id)=>({id,title:'To-do '+id,type:'S',isActive:true,time:'09:00:00'}));
for(const [routineCount,entryCount] of [[0,0],[3,0],[0,3],[4,0],[6,0],[0,5],[2,4],[3,2],[1,1]]){
 test(`${routineCount} routines + ${entryCount} entries share three slots`,()=>{
  const result=preview({routines:routines(routineCount)},entries(entryCount)),total=routineCount+entryCount;
  assert.equal(result.total,total);assert.equal(result.hidden,Math.max(0,total-3));
  assert.equal((result.html.match(/class="(?:routine-chip|calendar-entry-chip)/g)||[]).length,Math.min(total,3));
  assert.equal((result.html.match(/class="more-routines"/g)||[]).length,total>3?1:0);
 });
}
test('a preview rebuild does not mutate the underlying full-day lists',()=>{
 const day={routines:routines(6)},other=entries(4),before=JSON.stringify([day,other]);
 preview(day,other);preview(day,other);assert.equal(JSON.stringify([day,other]),before);
});
test('calendar names and entry titles are escaped before inserting markup',()=>{
 const result=preview({routines:[{name:'<img src=x onerror=bad()>',typeCode:'Gym'}]},[{title:'<script>bad()</script>',type:'A',isActive:false}]);
 assert(!result.html.includes('<img'));assert(!result.html.includes('<script>'));assert(result.html.includes('&lt;img'));
 assert(result.html.includes('entry-inactive'));
});
test('missing and estimated history have distinct accessible labels',()=>{
 const label=sandbox.window.PlannerCalendarNavigation.dayLabel;
 const day={date:'2026-11-19',routines:[],isHoliday:false,isWorkday:false};
 assert.match(label({...day,historyStatus:'Unavailable'},0),/History unavailable/);
 assert.match(label({...day,historyStatus:'Estimated'},0),/Estimated from current settings/);
 assert.doesNotMatch(label({...day,historyStatus:'Captured'},0),/Estimated/);
});
