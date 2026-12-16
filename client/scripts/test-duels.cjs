const test=require('node:test');const assert=require('node:assert/strict');const fs=require('node:fs');const ts=require('typescript');const vm=require('node:vm');
function fixture(){let next=0;const timeouts=new Map(),intervals=new Map(),sockets=[];let changed=0;const statuses=[];
 class Socket{static OPEN=1;constructor(url){this.url=url;this.readyState=1;this.sent=[];sockets.push(this);}send(v){this.sent.push(v);}close(){this.readyState=3;this.onclose?.();}receive(v){this.onmessage({data:v});}}
 const context={exports:{},URL,location:{origin:'http://localhost'},WebSocket:Socket,Date,JSON,clearTimeout:id=>timeouts.delete(id),clearInterval:id=>intervals.delete(id),setTimeout:fn=>{timeouts.set(++next,fn);return next;},setInterval:fn=>{intervals.set(++next,fn);return next;}};
 vm.runInNewContext(ts.transpileModule(fs.readFileSync(require('node:path').join(__dirname,'../src/app/duels/duel-live.ts'),'utf8'),{compilerOptions:{target:ts.ScriptTarget.ES2022,module:ts.ModuleKind.CommonJS}}).outputText,context);
 const stop=context.exports.connectDuel('http://localhost/api',()=> 'fresh-token','room-1',()=>changed++,v=>statuses.push(v));return {sockets,statuses,timeouts,intervals,stop,get changed(){return changed;}};}
 test('direct WebSocket authenticates and waits for the JSON handshake before subscribing',()=>{const f=fixture(),s=f.sockets[0];assert.equal(s.url.protocol,'ws:');assert.equal(s.url.searchParams.get('access_token'),'fresh-token');s.onopen();assert.deepEqual(JSON.parse(s.sent[0].slice(0,-1)),{protocol:'json',version:1});assert.equal(s.sent.length,1);s.receive('{}\x1e');assert.equal(JSON.parse(s.sent[1].slice(0,-1)).target,'Subscribe');assert.equal(f.changed,0);f.stop();});
 test('fragmented and combined records deliver subscribe completion and invalidations',()=>{const f=fixture(),s=f.sockets[0];s.onopen();s.receive('{');s.receive('}\x1e{"type":3,"invocationId":"subscribe"}\x1e{"type":1,"target":"Changed","arguments":["room-1"]}\x1e');assert.equal(f.changed,2);assert.equal(f.statuses.at(-1),true);f.stop();});
 test('reconnect obtains a new connection and disposal cancels every retry and heartbeat',()=>{const f=fixture(),s=f.sockets[0];s.onopen();s.receive('{}\x1e{"type":3,"invocationId":"subscribe"}\x1e');s.close();assert.equal(f.statuses.at(-1),false);const retry=[...f.timeouts.values()].at(-1);retry();assert.equal(f.sockets.length,2);f.stop();assert.equal(f.timeouts.size,0);assert.equal(f.intervals.size,0);});
 test('handshake errors never mark the connection ready',()=>{const f=fixture();f.sockets[0].receive('{"error":"not supported"}\x1e');assert.equal(f.statuses.includes(true),false);f.stop();});

function presentation(){const context={exports:{}};vm.runInNewContext(ts.transpileModule(fs.readFileSync(require('node:path').join(__dirname,'../src/app/duels/duel-presentation.ts'),'utf8'),{compilerOptions:{target:ts.ScriptTarget.ES2022,module:ts.ModuleKind.CommonJS}}).outputText,context);return context.exports;}
test('countdown advances without input and replayed command timestamps cannot reset it',()=>{
 const {DuelCountdown}=presentation();const clock=new DuelCountdown();const snapshot={serverTimeUtc:'2026-12-16T12:00:00Z',deadlineUtc:'2026-12-16T12:00:30Z',remainingSeconds:30};
 clock.accept(snapshot,true,100,100);assert.equal(clock.seconds(100),30);assert.equal(clock.seconds(3100),27);
 clock.accept(snapshot,false,3100,3100);assert.equal(clock.seconds(3100),27);assert.equal(clock.seconds(30100),0);
});
test('pause freezes remaining time and the next turn starts from its own deadline',()=>{
 const {DuelCountdown}=presentation();const clock=new DuelCountdown();clock.accept({serverTimeUtc:'2026-12-16T12:00:10Z',deadlineUtc:null,remainingSeconds:18},true,100,100);
 assert.equal(clock.seconds(5100),18);clock.accept({serverTimeUtc:'2026-12-16T12:00:20Z',deadlineUtc:'2026-12-16T12:00:38Z',remainingSeconds:18},true,5100,5100);assert.equal(clock.seconds(8100),15);
 clock.accept({serverTimeUtc:'2026-12-16T12:00:25Z',deadlineUtc:'2026-12-16T12:00:55Z',remainingSeconds:30},true,10100,10100);assert.equal(clock.seconds(10100),30);
});
test('permanent authorization or validation errors are not offered as retryable actions',()=>{const {retryableDuelError}=presentation();for(const status of [400,401,403,404,409])assert.equal(retryableDuelError(status),false);for(const status of [0,408,429,500,503])assert.equal(retryableDuelError(status),true);});
