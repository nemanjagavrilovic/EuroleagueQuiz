const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const Module = require('node:module');
const ts = require('typescript');
function load(relative) {
  const filename = path.resolve(__dirname, '../src/app', relative);
  const result = ts.transpileModule(fs.readFileSync(filename, 'utf8'), { compilerOptions: { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.CommonJS } });
  const loaded = new Module(filename, module); loaded.filename = filename; loaded.paths = module.paths; loaded._compile(result.outputText, filename); return loaded.exports;
}
const { animateNumber, easeOutCubic } = load('shared/animation/animate-number.ts');
const { higherLowerShortcut, restoreOutcomes } = load('higher-lower-presentation.ts');
function clock() {
  let time = 0, next = 0; const callbacks = new Map();
  return { now: () => time, request: callback => { callbacks.set(++next, callback); return next; }, cancel: id => callbacks.delete(id),
    step: value => { time = value; const batch = [...callbacks.values()]; callbacks.clear(); batch.forEach(callback => callback(time)); }, pending: () => callbacks.size };
}
for (const [from, to] of [[44,38.6],[9.5,11.2],[0,10],[60,0]]) test(`animates ${from} to ${to} and lands exactly on the server value`, () => {
  const scheduler = clock(); const values = []; let completed = 0;
  animateNumber({ from,to,clock:scheduler,onValue:value=>values.push(value),onComplete:()=>completed++ });
  assert.equal(values[0],from); scheduler.step(500); assert.equal(values.at(-1),from+(to-from)*easeOutCubic(.5)); assert.equal(completed,0);
  scheduler.step(1000); assert.equal(values.at(-1),to); assert.equal(completed,1); assert.equal(scheduler.pending(),0);
});
test('zero-change points still respect the decision lock duration',()=>{
  const scheduler=clock();let completed=false;animateNumber({from:0,to:0,duration:150,clock:scheduler,onValue:()=>{},onComplete:()=>completed=true});
  scheduler.step(149);assert.equal(completed,false);scheduler.step(150);assert.equal(completed,true);
});
test('cancellation stops frames and completion during navigation or restart',()=>{
  const scheduler=clock();let updates=0,completed=false;const cancel=animateNumber({from:44,to:38.6,clock:scheduler,onValue:()=>updates++,onComplete:()=>completed=true});
  scheduler.step(250);cancel();const previous=updates;scheduler.step(2000);assert.equal(updates,previous);assert.equal(completed,false);assert.equal(scheduler.pending(),0);
});
test('reduced motion immediately presents the exact result without scheduling frames',()=>{
  const scheduler=clock();let value,completed=false;animateNumber({from:44,to:38.6,reducedMotion:true,clock:scheduler,onValue:v=>value=v,onComplete:()=>completed=true});
  assert.equal(value,38.6);assert.equal(completed,true);assert.equal(scheduler.pending(),0);
});
const key=(value,overrides={})=>({key:value,repeat:false,ctrlKey:false,altKey:false,metaKey:false,...overrides});
const awaiting={answer:true,next:false,bank:false,blocked:false};const decision={answer:false,next:true,bank:true,blocked:false};
test('answer shortcuts are valid only while awaiting an answer',()=>{
  for(const [k,action] of [['h','higher'],['H','higher'],['ArrowUp','higher'],['l','lower'],['L','lower'],['ArrowDown','lower']]){
    assert.equal(higherLowerShortcut(key(k),awaiting,false,false),action);assert.equal(higherLowerShortcut(key(k),decision,false,false),null);
  }
});
test('decision shortcuts respect banking, continuation and native button activation',()=>{
  assert.equal(higherLowerShortcut(key('Enter'),awaiting,false,false),null);assert.equal(higherLowerShortcut(key('b'),awaiting,false,false),null);
  assert.equal(higherLowerShortcut(key('Enter'),decision,false,false),'next');assert.equal(higherLowerShortcut(key('B'),decision,false,false),'bank');
  assert.equal(higherLowerShortcut(key('Enter'),decision,false,true),null);
});
test('modals, requests, repeats, modifiers and editable controls block gameplay shortcuts',()=>{
  for(const overrides of [{repeat:true},{ctrlKey:true},{altKey:true},{metaKey:true}])assert.equal(higherLowerShortcut(key('h',overrides),awaiting,false,false),null);
  assert.equal(higherLowerShortcut(key('h'),awaiting,true,false),null);assert.equal(higherLowerShortcut(key('h'),{...awaiting,blocked:true},false,false),null);
  assert.equal(higherLowerShortcut(key('?'),awaiting,false,false),'help');assert.equal(higherLowerShortcut(key('?'),{...awaiting,blocked:true},false,false),null);
});
test('progress history preserves successes when a later answer resets points',()=>{
  let history=restoreOutcomes([],1,{questionNumber:1,correct:true});history=restoreOutcomes(history,2,{questionNumber:2,correct:false});
  assert.deepEqual(history.slice(0,3),['correct','incorrect',null]);assert.equal(history.length,10);
});
test('history never invents unknown answers or accepts saved results for future questions',()=>{
  const history=restoreOutcomes(Array(10).fill('correct'),2,{questionNumber:2,correct:false});assert.deepEqual(history.slice(0,3),['correct','incorrect',null]);
  assert.deepEqual(restoreOutcomes(null,3,{questionNumber:3,correct:true}).slice(0,4),['unknown','unknown','correct',null]);
});
