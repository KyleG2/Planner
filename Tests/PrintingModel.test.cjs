// Pure saved-view ordering, filtering, identity and duplex packing checks.
const test=require('node:test'),assert=require('node:assert/strict');
const model=require('../Planner App/wwwroot/js/planner-print-model.js');
test('day preserves pending order, timing/source meaning and actual completion ordering',()=>{
 const items=[
  {title:'Then task',time:'10:00',immediatelyAfter:true,group:'Routine / Step',isCompleted:false},
  {title:'Ongoing checklist',type:'Permanent list',time:null,isCompleted:false},
  {title:'Later completion',isCompleted:true,completedAtUtc:'2026-11-25T01:00:00Z',sequence:2},
  {title:'Earlier completion',isCompleted:true,completedAtUtc:'2026-11-24T12:00:00Z',sequence:1}
 ];
 const snapshot={date:'2026-11-24',items},plan=model.day(snapshot,true);
 assert.deepEqual(plan.sections.map(s=>s.rows.length),[1,1,2]);
 assert.equal(plan.sections[0].rows[0].text,'Then task\\nRoutine / Step'.replace('\\n','\n'));
 assert.match(plan.sections[0].rows[0].meta,/Then.*10:00/);
 assert.equal(plan.sections[2].rows[0].text,'Earlier completion');
 assert.match(plan.sections[2].rows[1].meta,/Completed 25 November 2026/);
 assert.equal(model.day(snapshot,false).sections[2].rows.length,0);
 assert.equal(snapshot.items.length,4);
 assert.throws(()=>model.day({...snapshot,historyStatus:'Unavailable'},true),/captured history/);
});
test('occurrence cards use displayed items, template state and single-task completion rather than activity',()=>{
 const v={entry:{type:'R',title:'List',date:'2026-11-01',items:[{text:'Wrong definition'}]},
  occurrenceDate:'2026-11-24',items:[{text:'Saved first',isChecked:false},{text:'Done',isChecked:true,position:2}]};
 assert.deepEqual(model.todo(v,false).rows.map(r=>r.text),['Saved first']);
 assert.equal(model.todo(v,true).rows[1].checked,true);
 assert.match(model.todo(v,true).context,/24 November 2026/);
 assert.equal(model.todo({...v,isTemplate:true},false).rows.length,2);
 assert.equal(model.todo({...v,isTemplate:true},false).rows.some(r=>r.checked),false);
 assert.match(model.todo({...v,isArchived:true},false).warning,/checkmarks are unavailable/);
 const single={entry:{type:'S',title:'Only once'},isActive:false,items:[]};
 assert.equal(model.todo(single,false).rows[0].checked,false);
 assert.equal(model.todo(single,false).title,'');
 assert.equal(model.todo(single,false).rows[0].text,'Only once');
 assert.equal(model.todo({...single,entry:{...single.entry,completedAtUtc:'2026-11-24T10:00:00Z'}},false).rows.length,0);
});
test('single-sided and mirrored duplex sheets account for every side exactly once',()=>{
 for(let n=1;n<=25;n++){
  const cards=Array.from({length:n},(_,id)=>({id}));
  for(const duplex of [false,true]){
   const pages=model.sheets(cards,duplex);
   assert.equal(new Set(pages.flatMap(p=>p.slots.filter(Boolean))).size,n);
   assert.equal(pages.flatMap(p=>p.slots.filter(Boolean)).length,n);
   assert.equal(pages.every(p=>p.slots.length===4&&p.slots.some(Boolean)),true);
   if(!duplex)assert.equal(pages.length,Math.ceil(n/4));
   else for(let i=0;i<pages.length;i+=2){
    const front=pages[i],back=pages[i+1];
    assert.equal(front.face,'Front');
    if(back)for(let slot=0;slot<4;slot++)if(back.slots[slot^1])
     assert.equal(back.slots[slot^1].id,front.slots[slot].id+1);
   }
  }
 }
 assert.equal(model.sheets([{id:0}],true).length,1);
});

test('all presets keep paired sides in the same selection/copy with exact slot mirrors',()=>{
 for(const {slots} of Object.values(model.presets))for(const lengths of [[1,1,1,1,1,1,1],[3,5,2,1],[200,3]]){
  const cards=lengths.flatMap((n,set)=>Array.from({length:n},(_,id)=>({setKey:String(set),id})));
  const pages=model.sheets(cards,true,slots),found=pages.flatMap(p=>p.slots.filter(Boolean));
  assert.equal(found.length,cards.length);assert.equal(new Set(found).size,cards.length);
  assert.equal(pages.at(-1).alignment||false,false,'No unused terminal back');
  for(let i=0;i<pages.length;i+=2){
   const front=pages[i],back=pages[i+1];assert.equal(front.face,'Front');
   if(back){assert.equal(back.face,'Back');assert.equal(back.sheet,front.sheet);
    for(let slot=0;slot<slots;slot++)if(back.slots[slot^1]){
     assert.equal(back.slots[slot^1].setKey,front.slots[slot].setKey);
     assert.equal(back.slots[slot^1].id,front.slots[slot].id+1);
    }
   }
  }
 }
 assert.throws(()=>model.sheets([],true,8),/supported card size/);
});

test('Single tasks share cards, retain dates and respect completed filtering',()=>{
 const one={entry:{type:'S',title:'One',date:'2026-11-29'}};
 const two={entry:{type:'T',title:'Two',completedThroughDate:'2026-11-30'},occurrenceDate:'2026-11-30'};
 const list={entry:{type:'O',title:'List'},items:[{text:'List item'}]};
 const [tasks,other]=model.todoSets([one,list,two],true);
 assert.equal(tasks.title,'Single to-dos');
 assert.deepEqual(tasks.rows.map(r=>[r.text,r.meta,r.checked]),[['One','29 November 2026',false],['Two','30 November 2026',true]]);
 assert.equal(other.title,'List');
 assert.equal(model.todoSets([one,two],false)[0].rows.length,1);
 assert.equal(model.todoSets([one],true)[0].title,'');
 assert.equal(model.todoSets([one,one],true)[0].context,'29 November 2026');
});
