const test=require('node:test'),assert=require('node:assert/strict'),fs=require('node:fs'),path=require('node:path'),Module=require('node:module'),ts=require('typescript');
function load(relative){const file=path.resolve(__dirname,'../src/app',relative);const result=ts.transpileModule(fs.readFileSync(file,'utf8'),{compilerOptions:{target:ts.ScriptTarget.ES2022,module:ts.ModuleKind.CommonJS}});const mod=new Module(file,module);mod.filename=file;mod.paths=module.paths;mod._compile(result.outputText,file);return mod.exports;}
const {crc32,storedZip}=load('shared/downloads/stored-zip.ts');const {trendPoints,metricsCsv,dailyChart}=load('admin-report/community-report.model.ts');
test('CRC32 matches the standard reference vector',()=>assert.equal(crc32(new TextEncoder().encode('123456789')),0xcbf43926));
test('ZIP preserves UTF-8 text and binary image bytes with valid entry signatures',()=>{
 const value=new TextEncoder().encode('EuroLeague — community 🏀');const bytes=storedZip([{name:'post.txt',data:value},{name:'graphic.png',data:new Uint8Array([137,80,78,71])}],new Date('2026-12-07T12:00:00Z'));
 const view=new DataView(bytes.buffer);assert.equal(view.getUint32(0,true),0x04034b50);const nameLength=view.getUint16(26,true);const size=view.getUint32(18,true);
 assert.equal(new TextDecoder().decode(bytes.slice(30,30+nameLength)),'post.txt');assert.deepEqual(bytes.slice(30+nameLength,30+nameLength+size),value);
 assert.equal(view.getUint32(bytes.length-22,true),0x06054b50);assert.equal(view.getUint16(bytes.length-12,true),2);
});
test('ZIP rejects traversal names and duplicates',()=>{
 assert.throws(()=>storedZip([{name:'../private',data:new Uint8Array()}]));assert.throws(()=>storedZip([{name:'post.txt',data:new Uint8Array()},{name:'post.txt',data:new Uint8Array()}]));
});
test('zero, single-day and non-zero trends stay finite and within chart bounds',()=>{
 assert.deepEqual(trendPoints([]),[]);
 for(const data of [[{date:'2026-12-07',gameRuns:0}],[{date:'2026-12-06',gameRuns:0},{date:'2026-12-07',gameRuns:12}]])for(const point of trendPoints(data)){assert.ok(Number.isFinite(point.x)&&Number.isFinite(point.y));assert.ok(point.x>=22&&point.x<=698&&point.y>=22&&point.y<=168);}
});
test('CSV contains the actual aggregate values and escapes quoted labels',()=>{
 const csv=metricsCsv({totalGameRuns:12,newVerifiedAccounts:2,guestIdentities:5,audience:{registeredGameStarts:8,guestGameStarts:4,totalGameStarts:12,registeredShare:66.7,guestShare:33.3},daily:[{date:'2026-12-07',gameRuns:12}],games:[{name:'A "quoted", game',gameRuns:12}]});
 assert.match(csv,/"Audited registered game starts","","","8"/);assert.match(csv,/"Audited guest game starts","","","4"/);
 assert.match(csv,/"Recorded game runs","","","12"/);assert.match(csv,/A ""quoted"", game/);assert.match(csv,/2026-12-07/);
});

test('daily axes label every date and share an integer scale for short, empty and long periods',()=>{
 for(const length of [0,1,7,20,30,90]){
  const days=Array.from({length},(_,i)=>({date:new Date(Date.UTC(2026,10,18+i)).toISOString().slice(0,10),gameRuns:i%6}));
  const chart=dailyChart(days);
  assert.equal(chart.points.length,length);
  assert.equal(chart.ticks[0].value,0);
  assert.ok(chart.ticks.length>=2&&chart.ticks.length<=6);
  assert.ok(chart.ticks.every(tick=>Number.isInteger(tick.value)&&Number.isFinite(tick.y)));
  for(const point of chart.points){assert.match(point.label,/^\d{2}\/\d{2}$/);assert.ok(point.y>=chart.top&&point.y<=chart.bottom);}
  if(length>1)assert.ok(chart.points[1].x-chart.points[0].x>=30);
 }
 const days=[{date:'2026-11-18',gameRuns:1}];
 assert.deepEqual(dailyChart(days,936,260,143).ticks,dailyChart([{date:'2026-11-19',gameRuns:143}],936,260,143).ticks);
 assert.equal(dailyChart([{date:'2026-11-18',gameRuns:0}]).points[0].y,dailyChart([]).bottom);
});
