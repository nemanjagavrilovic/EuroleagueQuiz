// Browser regression against the built Angular portal and an isolated API fixture.
// Usage: PLAYWRIGHT_MODULE=/path/to/playwright node scripts/test-duel-ui.cjs
// No real API, database, user account or production endpoint is contacted.
const assert=require('node:assert/strict');const http=require('node:http');const fs=require('node:fs');const path=require('node:path');
const {chromium}=require(process.env.PLAYWRIGHT_MODULE||'playwright');
const {WebSocketServer}=require(process.env.WS_MODULE||'ws');
const root=path.resolve(__dirname,'../dist/euroleague-quiz-client/browser');
const host='11111111-1111-4111-8111-111111111111',guest='22222222-2222-4222-8222-222222222222';
const row=['Real Madrid','Olympiacos','Barcelona'],column=['Monaco','Fenerbahce','Efes'];
const grid={rowTeams:row.map((name,i)=>({id:i+1,name})),columnTeams:column.map((name,i)=>({id:i+4,name}))};
let room,delayGet=false,loseAnswer=false,retryFailure=false;const commands=[];const searchHeaders=[];const duelReportRequests=[];let failDuelReport=false;
const sockets=new Set();
const notify=()=>{for(const s of sockets)if(s.readyState===1)s.send(JSON.stringify({type:1,target:'Changed',arguments:[room.id]})+'\x1e');};
function view(){const now=Date.now();return {...room,serverTimeUtc:new Date(now).toISOString(),remainingSeconds:room.deadlineUtc?Math.max(0,(Date.parse(room.deadlineUtc)-now)/1000):room.remainingSeconds};}
function board(){room.drawOfferId=null;room.drawOfferedBy=null;room.drawDeclinedBy=null;room.lastDrawOfferId=null;room.canOfferDraw=true;room.outcome=null;room.winnerId=null;room.matchId=require('node:crypto').randomUUID();room.grid=grid;room.cells=Array.from({length:9},(_,index)=>({index,sign:null,playerName:null}));room.phase='Countdown';room.turn=1;room.turnUserId=host;room.deadlineUtc=new Date(Date.now()+1200).toISOString();room.players[0].ready=false;room.players[1].ready=false;room.players.forEach(p=>p.rematch=false);room.revision++;}
function json(res,value,status=200){res.writeHead(status,{'content-type':'application/json','cache-control':'no-store'});res.end(JSON.stringify(value));}
const jwt='e30.'+Buffer.from(JSON.stringify({exp:Math.floor(Date.now()/1000)+3600,sub:host})).toString('base64url')+'.fixture';
const server=http.createServer(async(req,res)=>{
 const url=new URL(req.url,'http://fixture');let text='';for await(const chunk of req)text+=chunk;const body=text?JSON.parse(text):{};
 if(url.pathname==='/api/auth/refresh'&&req.headers['x-fixture-guest'])return json(res,{message:'Not signed in'},401);
 if(url.pathname==='/api/auth/refresh')return json(res,{accessToken:jwt,accessTokenExpiresAtUtc:new Date(Date.now()+3600000).toISOString(),user:{id:host,email:'alex@example.test',displayName:'Alex Demo',roles:req.headers['x-fixture-admin']?['Admin']:['Free'],subscriptionPlan:'Free'}});
 if(url.pathname==='/api/admin/audit-logs/duel-activity'){
  duelReportRequests.push(Object.fromEntries(url.searchParams));
  if(failDuelReport)return json(res,{message:'Report unavailable'},503);
  return json(res,{matchesStarted:12,rematchesStarted:3,invitationsCreated:9,startedToday:2,today:'2026-12-17',trackingStartedAtUtc:'2026-12-17T10:00:00Z',fromUtc:url.searchParams.get('fromUtc'),toUtc:url.searchParams.get('toUtc')});
 }
 if(url.pathname==='/api/admin/audit-logs/guests-today')return json(res,{uniqueGuests:5,date:'2026-12-17',resetsAtUtc:'2026-12-18T00:00:00Z'});
 if(url.pathname==='/api/admin/audit-logs/guest-activity')return json(res,{uniqueGuests:5,gamesPlayed:8,completedGames:4,completionRate:50,trackingStartedAtUtc:null,games:[]});
 if(url.pathname==='/api/admin/audit-logs/community-report')return json(res,{message:'Separate report unavailable in fixture'},503);
 if(url.pathname==='/api/admin/audit-logs')return json(res,{entries:[{id:1,occurredAtUtc:'2026-12-17T10:00:00Z',actorType:'System',actorDisplayName:'System',action:'Duel.Started',result:'Success',entityType:'DuelMatch',entityId:'match-demo',detailsJson:'{"difficulty":"Easy","isRematch":false}'}],page:1,pageSize:25,totalCount:1,totalPages:1});
 if(url.pathname==='/api/duels/history')return json(res,[]);
 if(url.pathname==='/api/duels/history/page'){
  const page=Number(url.searchParams.get('page')||1);const all=Array.from({length:23},(_,i)=>({id:'history-'+i,roomId:'old',hostId:host,opponentId:guest,opponentName:'Rival '+(i+1),winnerId:i%3===0?host:i%3===1?guest:null,outcome:'Win',difficulty:'Normal',finishedAtUtc:'2026-12-16T12:00:00Z'}));
  return json(res,{items:all.slice((page-1)*10,page*10),page,pageSize:10,totalCount:all.length});
 }
 if(url.pathname==='/api/duels'&&req.method==='POST'){
  room={id:body.commandId,revision:1,difficulty:body.difficulty,phase:'Lobby',expiresAtUtc:new Date(Date.now()+600000).toISOString(),hostId:host,opponentId:null,players:[{id:host,name:'Alex Demo',sign:'X',connected:true,ready:false,rematch:false,timeouts:0,recoverySeconds:30}],candidates:[],grid:null,cells:[],matchId:null,turnUserId:null,turn:0,deadlineUtc:null,remainingSeconds:0,winnerId:null,outcome:null,message:null};
  return setTimeout(()=>json(res,{...view(),inviteToken:'fixture-invite-token'}),1400);
 }
 if(url.pathname===`/api/duels/${room?.id}`){return delayGet?setTimeout(()=>json(res,view()),500):json(res,view());}
 if(url.pathname===`/api/duels/${room?.id}/commands`){commands.push(body);
  if(body.action==='approve'){room.opponentId=guest;room.players.push({id:guest,name:'Jamie Demo',sign:'O',connected:true,ready:true,rematch:false,timeouts:0,recoverySeconds:30});room.candidates=[];room.revision++;notify();return json(res,view());}
  if(body.action==='ready')return setTimeout(()=>{board();notify();json(res,view());},1100);
  if(body.action==='answer'){
   if(retryFailure){retryFailure=false;return json(res,{message:'Temporary fixture interruption.'},503);}
   room.cells[body.cell]={index:body.cell,sign:'X',playerName:'Alex Player'};room.turn++;room.turnUserId=guest;room.deadlineUtc=new Date(Date.now()+30000).toISOString();room.revision++;notify();
   if(loseAnswer){loseAnswer=false;return setTimeout(()=>json(res,{message:'Response lost after commit.'},503),500);}return json(res,view());
  }
  if(body.action==='offer-draw'){room.drawOfferId=body.commandId;room.lastDrawOfferId=body.commandId;room.drawOfferedBy=host;room.canOfferDraw=false;room.revision++;notify();return json(res,view());}
  if(body.action==='decline-draw'||body.action==='accept-draw'){room.drawOfferId=null;room.drawOfferedBy=null;if(body.action==='accept-draw'){room.phase='Finished';room.outcome='Draw';room.winnerId=null;room.deadlineUtc=null;}else{room.drawDeclinedBy=host;}room.revision++;notify();return json(res,view());}
  if(body.action==='decline-rematch'){room.players.forEach(p=>p.rematch=false);room.rematchDeclinedBy=host;room.revision++;notify();return json(res,view());}
  if(body.action==='rematch')return setTimeout(()=>{board();room.players[0].sign='O';room.players[1].sign='X';notify();json(res,view());},900);
  return json(res,view());
 }
 if(url.pathname==='/api/players/search'){
  searchHeaders.push(req.headers.authorization);const term=url.searchParams.get('term');
  if(term==='Slow')return setTimeout(()=>json(res,[{id:2,displayName:'Stale Player'}]),650);
  if(term==='Fail')return setTimeout(()=>json(res,{message:'Old search failed'},503),650);
  if(term==='Fast')return json(res,[{id:3,displayName:'Latest Player'}]);
  return json(res,[{id:1,externalId:'1',displayName:'Alex Player'}]);
 }
 if(url.pathname.startsWith('/api/'))return json(res,{});
 let file=path.join(root,decodeURIComponent(url.pathname));if(!file.startsWith(root)){res.writeHead(403);return res.end();}
 if(!fs.existsSync(file)||!fs.statSync(file).isFile())file=path.join(root,'index.html');
 const types={'.html':'text/html','.js':'text/javascript','.css':'text/css','.svg':'image/svg+xml','.png':'image/png','.jpg':'image/jpeg','.woff2':'font/woff2'};
 res.writeHead(200,{'content-type':types[path.extname(file)]||'application/octet-stream'});fs.createReadStream(file).pipe(res);
});
const wsServer=new WebSocketServer({server});wsServer.on('connection',socket=>{sockets.add(socket);socket.on('close',()=>sockets.delete(socket));socket.on('message',data=>{for(const part of data.toString().split('\x1e').filter(Boolean)){const msg=JSON.parse(part);if(msg.protocol==='json')socket.send('{}\x1e');if(msg.target==='Subscribe')socket.send('{"type":3,"invocationId":"subscribe"}\x1e');}});});
const tick=setInterval(()=>{if(room?.phase==='Countdown'&&Date.parse(room.deadlineUtc)<=Date.now()){room.phase='Playing';room.deadlineUtc=new Date(Date.now()+30000).toISOString();room.revision++;notify();}},50);
(async()=>{
 await new Promise(resolve=>server.listen(0,'127.0.0.1',resolve));const origin=`http://127.0.0.1:${server.address().port}`;const browser=await chromium.launch({headless:true,...(process.env.PLAYWRIGHT_CHANNEL?{channel:process.env.PLAYWRIGHT_CHANNEL}:{})});
 const context=await browser.newContext({viewport:{width:1280,height:800},permissions:['clipboard-read','clipboard-write']});
 await context.route('https://**/*',route=>route.abort());const page=await context.newPage();page.setDefaultTimeout(10000);const errors=[];page.on('pageerror',e=>errors.push(e.message));
 const check=async(name,fn)=>{await fn();process.stdout.write(`PASS ${name}\n`);};
 const wait=async(selector,text)=>page.waitForFunction(({selector,text})=>document.querySelector(selector)?.textContent.includes(text),{selector,text},{timeout:10000});
 try {
  await page.goto(origin+'/duels');await page.getByRole('button',{name:'Create duel',exact:true}).waitFor();if(await page.getByRole('button',{name:'Essential only',exact:true}).isVisible())await page.getByRole('button',{name:'Essential only',exact:true}).click();
  await check('Courtside desktop header has larger navigation, NEW badge and working disclosure menus',async()=>{
   const header=page.locator('.site-header'),nav=header.getByRole('navigation',{name:'Main navigation'});
   const top=await header.locator('.header-inner').boundingBox(),rail=await header.locator('.navigation-band').boundingBox();
   assert.ok(rail.y>=top.y+top.height);
   assert.ok(await nav.getByRole('link',{name:'Games',exact:true}).evaluate(n=>parseFloat(getComputedStyle(n).fontSize)>=17));
   assert.equal(await nav.locator('.feature-badge').innerText(),'NEW');
   assert.equal(await header.getByRole('button',{name:'Open navigation',exact:true}).isVisible(),false);
   const more=header.getByRole('button',{name:'More',exact:true});await more.click();
   assert.equal(await nav.getByRole('link',{name:'Popular players',exact:true}).isVisible(),true);
   assert.match(await nav.getByRole('link',{name:'How points work',exact:true}).getAttribute('href'),/scoring$/);
   await page.keyboard.press('Escape');assert.equal(await more.getAttribute('aria-expanded'),'false');assert.equal(await more.evaluate(n=>n===document.activeElement),true);
   await more.click();await header.getByRole('button',{name:/^Account menu for/}).click();
   assert.equal(await more.getAttribute('aria-expanded'),'false');assert.equal(await header.getByRole('menuitem',{name:'Profile',exact:true}).isVisible(),true);
   await page.keyboard.press('Escape');assert.equal(await header.getByRole('button',{name:/^Account menu for/}).evaluate(n=>n===document.activeElement),true);
   if(process.env.DUEL_SCREENSHOT_DIR){fs.mkdirSync(process.env.DUEL_SCREENSHOT_DIR,{recursive:true});await page.screenshot({path:path.join(process.env.DUEL_SCREENSHOT_DIR,'courtside-header-desktop.png'),fullPage:false});}
  });
  await check('mobile header keeps every destination accessible and closes on navigation Escape and outside clicks',async()=>{
   for(const width of [320,375,768,900]){
    await page.setViewportSize({width,height:800});
    const header=page.locator('.site-header'),toggle=header.locator('.menu-toggle');
    await toggle.click();assert.equal(await toggle.getAttribute('aria-expanded'),'true');
    for(const name of ['Popular players','How to play','How points work'])assert.equal(await header.getByRole('link',{name,exact:true}).isVisible(),true);
    assert.equal(await header.locator('.feature-badge').isVisible(),true);
    assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
    await page.keyboard.press('Escape');assert.equal(await toggle.getAttribute('aria-expanded'),'false');assert.equal(await toggle.evaluate(n=>n===document.activeElement),true);
    await toggle.click();await header.getByRole('link',{name:/^Live duels/}).click();assert.equal(await toggle.getAttribute('aria-expanded'),'false');
    await toggle.click();await page.mouse.click(5,780);assert.equal(await toggle.getAttribute('aria-expanded'),'false');
   }
   await page.setViewportSize({width:901,height:800});assert.equal(await page.locator('.more-toggle').isVisible(),true);
   assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
   await page.setViewportSize({width:1280,height:800});
  });
  await check('history shows ten opponents per page with accurate navigation',async()=>{
   await page.getByText('Rival 1',{exact:true}).waitFor();
   assert.equal(await page.locator('.history-row').count(),10);
   const nav=page.getByRole('navigation',{name:'Duel history pages'});
   assert.equal(await nav.getByRole('button',{name:'Previous',exact:true}).isDisabled(),true);
   await nav.getByRole('button',{name:'Next',exact:true}).click();await page.getByText('Rival 11',{exact:true}).waitFor();
   await nav.getByRole('button',{name:'Next',exact:true}).click();await page.getByText('Rival 21',{exact:true}).waitFor();
   assert.equal(await page.locator('.history-row').count(),3);assert.equal(await nav.getByRole('button',{name:'Next',exact:true}).isDisabled(),true);
   await nav.getByRole('button',{name:'Previous',exact:true}).click();await page.getByText('Rival 11',{exact:true}).waitFor();
   const setup=await page.locator('.setup').boundingBox(),history=await page.locator('.history').boundingBox();
   assert.ok(history.x>setup.x+setup.width,'setup and history share the desktop row');
  });
  await check('slow creation shows loader, without fake Retry controls',async()=>{await page.getByRole('button',{name:'Create duel',exact:true}).click();await page.locator('app-basketball-loader .loader.overlay').waitFor();assert.equal(await page.getByRole('button',{name:'Retry connection',exact:true}).count(),0);assert.equal(await page.getByRole('button',{name:'Retry last action',exact:true}).count(),0);await page.waitForURL(/\/duels\/[a-f0-9-]+/);await page.getByRole('button',{name:'Copy invitation',exact:true}).waitFor();});
  await check('clipboard feedback appears without another click',async()=>{await page.getByRole('button',{name:'Copy invitation',exact:true}).click();await page.getByRole('button',{name:'Copied!',exact:true}).waitFor();await wait('.copy-feedback','copied to clipboard');assert.match(await page.evaluate(()=>navigator.clipboard.readText()),/#token=fixture-invite-token/);});
  await check('incoming opponent is highlighted above QR and approval clears the invitation',async()=>{
   room.candidates=[{id:guest,name:'Jamie Demo',connected:true}];room.revision++;notify();
   await page.locator('.arrival-notice').waitFor();
   const arrival=await page.locator('.arrival-notice').boundingBox(),invite=await page.locator('.invite-layout').boundingBox();
   assert.ok(arrival.y+arrival.height<=invite.y);
   await page.getByRole('button',{name:'Approve opponent',exact:true}).click();
   await page.locator('.arrival-confirmed').waitFor();assert.equal(await page.locator('.invite-layout').count(),0);
  });
  await check('preparing board shows loader and no Retry during an active command',async()=>{await page.getByRole('button',{name:"I'm ready",exact:true}).click();await page.locator('app-basketball-loader .loader.overlay').waitFor();assert.equal(await page.getByRole('button',{name:'Retry last action',exact:true}).count(),0);await wait('.turn','Your turn');});
  await check('turn clock counts down on its own under the real OnPush root',async()=>{const before=parseInt(await page.locator('.turn-clock strong').innerText());await page.waitForFunction(n=>parseInt(document.querySelector('.turn-clock strong').textContent)<n,before,{timeout:3000});assert.ok(parseInt(await page.locator('.turn-clock strong').innerText())>=26);});
  await check('desktop board is compact',async()=>{const box=await page.locator('.board').boundingBox();assert.ok(box.width<=391);assert.ok(box.height<=395);if(process.env.DUEL_SCREENSHOT_DIR){fs.mkdirSync(process.env.DUEL_SCREENSHOT_DIR,{recursive:true});await page.screenshot({path:path.join(process.env.DUEL_SCREENSHOT_DIR,'duel-desktop.png'),fullPage:true});}});
  await check('desktop panels line up 50/50 beneath the player cards',async()=>{
   for(const width of [1280,1014,768]){
    await page.setViewportSize({width,height:800});
    const boxes=await page.locator('.board-panel,.search-panel').evaluateAll(nodes=>nodes.map(n=>{const b=n.getBoundingClientRect();return {x:b.x,width:b.width};}));
    const names=await page.locator('.players > div').evaluateAll(nodes=>nodes.map(n=>{const b=n.getBoundingClientRect();return {x:b.x,width:b.width};}));
    assert.ok(Math.abs(boxes[0].width-boxes[1].width)<1);
    for(let i=0;i<2;i++){assert.ok(Math.abs(boxes[i].x-names[i].x)<1);assert.ok(Math.abs(boxes[i].width-names[i].width)<1);}
   }
   await page.setViewportSize({width:1280,height:800});
  });
  await check('latest search wins over delayed responses and delayed errors',async()=>{
   await page.getByRole('button',{name:'Real Madrid and Monaco',exact:true}).click();
   for(const older of ['Slow','Fail']){
    const sent=page.waitForRequest(r=>r.url().includes('/players/search?term='+older));
    await page.locator('#duel-search').fill(older);await sent;
    await page.locator('#duel-search').fill('Fast');
    await page.getByRole('option',{name:'Latest Player',exact:true}).waitFor();
    await new Promise(r=>setTimeout(r,750));
    assert.equal(await page.getByRole('option',{name:'Latest Player',exact:true}).count(),1);
    assert.equal(await page.getByRole('option',{name:'Stale Player',exact:true}).count(),0);
    assert.equal(await page.locator('#duel-search').getAttribute('aria-busy'),'false');
   }
  });
  await check('short input and changing cells invalidate outstanding searches',async()=>{
   for(const changeCell of [false,true]){
    const sent=page.waitForRequest(r=>r.url().includes('/players/search?term=Slow'));
    await page.locator('#duel-search').fill('Slow');await sent;
    if(changeCell)await page.getByRole('button',{name:'Real Madrid and Fenerbahce',exact:true}).click();
    else await page.locator('#duel-search').fill('x');
    await new Promise(r=>setTimeout(r,750));
    assert.equal(await page.getByRole('option').count(),0);
    assert.equal(await page.locator('#duel-search').getAttribute('aria-busy'),'false');
   }
  });
  await check('lost response after committed move does not leave a stale Retry',async()=>{loseAnswer=true;await page.getByRole('button',{name:'Real Madrid and Monaco',exact:true}).click();await page.locator('#duel-search').fill('Alex');await page.getByRole('option',{name:'Alex Player',exact:true}).click();await wait('.turn','Opponent');await new Promise(r=>setTimeout(r,900));assert.equal(await page.getByRole('button',{name:'Retry last action',exact:true}).count(),0);assert.equal(await page.locator('.error-box').count(),0);});
  await check('genuine transient failure can retry the exact same command UUID',async()=>{room.turnUserId=host;room.turn++;room.revision++;notify();await wait('.turn','Your turn');retryFailure=true;await page.getByRole('button',{name:'Real Madrid and Fenerbahce',exact:true}).click();await page.locator('#duel-search').fill('Alex');await page.getByRole('option',{name:'Alex Player',exact:true}).click();await page.getByRole('button',{name:'Retry last action',exact:true}).waitFor();const id=commands.at(-1).commandId;await page.getByRole('button',{name:'Retry last action',exact:true}).click();await wait('.turn','Opponent');assert.equal(commands.at(-1).commandId,id);assert.equal(await page.getByRole('button',{name:'Retry last action',exact:true}).count(),0);});
  room.phase='Finished';room.winnerId=host;room.outcome='Win';room.deadlineUtc=null;room.remainingSeconds=0;room.revision++;notify();await page.locator('.result-panel').waitFor();
  await check('incoming rematch opens a focused modal and may be declined',async()=>{room.players[1].rematch=true;room.revision++;notify();await page.getByRole('alertdialog').waitFor();assert.match(await page.getByRole('alertdialog').innerText(),/Jamie Demo wants a rematch/);notify();notify();assert.equal(await page.getByRole('alertdialog').count(),1);const declined=page.waitForResponse(r=>r.url().endsWith('/commands')&&r.request().postDataJSON()?.action==='decline-rematch');await page.getByRole('button',{name:'Not now',exact:true}).click();await declined;await page.waitForFunction(()=>!document.querySelector('[role=alertdialog]'));assert.equal(commands.at(-1).action,'decline-rematch');});
  await check('a new rematch request can be accepted through the modal',async()=>{await new Promise(r=>setTimeout(r,300));room.players[1].rematch=true;room.revision++;notify();await page.getByRole('alertdialog').waitFor();const oldMatch=room.matchId;await page.getByRole('alertdialog').getByRole('button',{name:'Accept rematch',exact:true}).click();await wait('.turn','Your turn');assert.notEqual(room.matchId,oldMatch);assert.equal(room.players[0].sign,'O');});
  await check('tablet and phone layouts keep search on-screen without horizontal overflow',async()=>{for(const size of [{width:768,height:694},{width:375,height:700},{width:320,height:568}]){await page.setViewportSize(size);await new Promise(r=>setTimeout(r,150));assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);const input=await page.locator('#duel-search').boundingBox();assert.ok(input.y>=0&&input.y+input.height<=size.height+1);if(size.width===375){const grid=await page.locator('.board').boundingBox();const dock=await page.locator('.search-panel').boundingBox();assert.ok(grid.y+grid.height<=dock.y+1,'grid must fit above the mobile search dock');if(process.env.DUEL_SCREENSHOT_DIR)await page.screenshot({path:path.join(process.env.DUEL_SCREENSHOT_DIR,'duel-mobile.png'),fullPage:false});}}});
  await check('draw offer is visible to sender and does not stop the clock',async()=>{
   room.canOfferDraw=true;room.deadlineUtc=new Date(Date.now()+30000).toISOString();room.revision++;notify();
   const offer=page.getByRole('button',{name:'Offer draw',exact:true});await offer.waitFor();await page.waitForFunction(()=>!Array.from(document.querySelectorAll('button')).find(b=>b.textContent==='Offer draw')?.disabled);
   const turn=room.turn,deadline=room.deadlineUtc;await offer.click();await wait('.draw-offer','Draw offer sent');
   assert.equal(room.turn,turn);assert.equal(room.deadlineUtc,deadline);assert.match(await page.locator('.draw-offer').innerText(),/Timer keeps running/);assert.equal(await offer.isDisabled(),true);assert.equal(await page.getByRole('alertdialog').count(),0);
   room.drawOfferId=null;room.drawOfferedBy=null;room.drawDeclinedBy=guest;room.revision++;notify();await page.getByText('Your opponent declined the draw.',{exact:true}).waitFor();
  });
  await check('incoming draw opens one popup while timer runs and can be declined or accepted',async()=>{
   const incoming=()=>{room.drawOfferId=require('node:crypto').randomUUID();room.drawOfferedBy=guest;room.drawDeclinedBy=null;room.revision++;notify();};
   incoming();await page.getByRole('alertdialog').waitFor();
   assert.match(await page.getByRole('alertdialog').innerText(),/Jamie Demo offers a draw/);
   assert.match(await page.getByRole('alertdialog').innerText(),/timer keeps running/);
   const seconds=Number(await page.locator('.turn-clock strong').innerText().then(s=>s.replace('s','')));
   await new Promise(r=>setTimeout(r,1200));
   assert.ok(Number((await page.locator('.turn-clock strong').innerText()).replace('s',''))<seconds);
   notify();notify();assert.equal(await page.getByRole('alertdialog').count(),1);
   await page.setViewportSize({width:320,height:700});
   assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
   await page.getByRole('button',{name:'Decline',exact:true}).click();await page.waitForFunction(()=>!document.querySelector('.draw-offer'));assert.equal(room.phase,'Playing');
   incoming();await page.getByRole('alertdialog').waitFor();await page.getByRole('alertdialog').getByRole('button',{name:'Accept draw',exact:true}).click();await wait('.result-panel','Draw');
   assert.equal(room.winnerId,null);assert.equal(await page.locator('.draw-offer').count(),0);
   room.players.forEach(p=>p.rematch=false);board();room.phase='Playing';room.deadlineUtc=new Date(Date.now()+30000).toISOString();room.revision++;notify();await wait('.turn','Your turn');
   assert.equal(await page.locator('.draw-offer').count(),0);await page.setViewportSize({width:1280,height:800});
  });
  await check('stale draw popup closes on match finish without declining or accepting it',async()=>{
   room.drawOfferId=require('node:crypto').randomUUID();room.drawOfferedBy=guest;room.revision++;notify();await page.getByRole('alertdialog').waitFor();const count=commands.length;
   room.phase='Finished';room.drawOfferId=null;room.drawOfferedBy=null;room.winnerId=guest;room.outcome='Win';room.deadlineUtc=null;room.revision++;notify();
   await page.waitForFunction(()=>!document.querySelector('[role=alertdialog]'));assert.equal(commands.length,count);
   board();room.phase='Playing';room.deadlineUtc=new Date(Date.now()+30000).toISOString();room.revision++;notify();await wait('.turn','Your turn');
  });
  await check('mobile dock moves above the visual keyboard viewport',async()=>{await page.setViewportSize({width:375,height:700});await page.evaluate(()=>{Object.defineProperty(visualViewport,'height',{configurable:true,get:()=>450});visualViewport.dispatchEvent(new Event('resize'));});await new Promise(r=>setTimeout(r,100));const input=await page.locator('#duel-search').boundingBox();assert.ok(input.y+input.height<=451);});
  await check('guest header shows account actions and remains usable on narrow screens',async()=>{
   const guestContext=await browser.newContext({viewport:{width:1280,height:800},extraHTTPHeaders:{'x-fixture-guest':'1'}});
   await guestContext.route('https://**/*',route=>route.abort());const guestPage=await guestContext.newPage();guestPage.on('pageerror',e=>errors.push(e.message));
   try{
    await guestPage.goto(origin+'/scoring');const header=guestPage.locator('.site-header');
    await header.getByRole('link',{name:'Create account',exact:true}).waitFor();assert.equal(await header.getByRole('link',{name:'Sign in',exact:true}).isVisible(),true);
    for(const width of [320,375,600,900,1014]){
     await guestPage.setViewportSize({width,height:800});assert.equal(await guestPage.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
     assert.equal(await header.getByRole('link',{name:'Sign in',exact:true}).isVisible(),true);
     if(width<=900){await header.getByRole('button',{name:'Open navigation',exact:true}).click();assert.equal(await header.locator('.feature-badge').isVisible(),true);await guestPage.keyboard.press('Escape');}
    }
   }finally{await guestContext.close();}
  });
  await check('admin duel activity shows totals, date filters and independent error handling',async()=>{
   const adminContext=await browser.newContext({viewport:{width:1280,height:900},extraHTTPHeaders:{'x-fixture-admin':'1'}});
   await adminContext.route('https://**/*',route=>route.abort());const adminPage=await adminContext.newPage();adminPage.on('pageerror',e=>errors.push(e.message));
   try{
    await adminPage.goto(origin+'/admin/audit-logs');const panel=adminPage.getByRole('region',{name:'Live Grid Duel'});
    await panel.getByText('Matches started',{exact:true}).waitFor();
    assert.deepEqual(await panel.locator('.duel-metrics strong').allTextContents(),['12','3','9']);
    assert.equal(await panel.locator('.duel-today strong').innerText(),'2');
    await adminPage.locator('input[name="fromDate"]').fill('2026-12-01');await adminPage.locator('input[name="toDate"]').fill('2026-12-17');
    await adminPage.getByRole('button',{name:'Apply',exact:true}).click();await adminPage.waitForFunction(()=>document.querySelector('.duel-metrics strong')?.textContent==='12');
    assert.ok(duelReportRequests.at(-1).fromUtc);assert.ok(duelReportRequests.at(-1).toUtc);
    await panel.getByRole('button',{name:'View match-start events',exact:true}).click();
    await adminPage.waitForFunction(()=>document.querySelector('select[name="action"]').value==='Duel.Started');
    await adminPage.waitForFunction(()=>document.querySelector('.duel-metrics strong')?.textContent==='12');
    assert.ok((await adminPage.locator('select[name="actorType"] option').allTextContents()).includes('System'));
    if(process.env.DUEL_SCREENSHOT_DIR)await adminPage.screenshot({path:path.join(process.env.DUEL_SCREENSHOT_DIR,'admin-duel-activity.png'),fullPage:false});
    await adminPage.setViewportSize({width:375,height:800});assert.equal(await adminPage.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
    failDuelReport=true;await adminPage.getByRole('button',{name:'Apply',exact:true}).click();await panel.getByText('Duel activity could not be loaded. Apply the filters to try again.',{exact:true}).waitFor();
    assert.equal(await adminPage.locator('.guest-activity').getByText('Guest gameplay',{exact:true}).isVisible(),true);
    assert.equal(await adminPage.locator('.audit-row').count(),1);
   }finally{failDuelReport=false;await adminContext.close();}
  });
  assert.ok(searchHeaders.length>0);assert.ok(searchHeaders.every(value=>value===undefined),'public player search must not send a bearer token');
  assert.deepEqual(errors,[]);process.stdout.write('All real-Angular browser checks passed. No real API or database was used.\n');
  if(process.env.DUEL_SCREENSHOT_DIR){fs.mkdirSync(process.env.DUEL_SCREENSHOT_DIR,{recursive:true});await page.screenshot({path:path.join(process.env.DUEL_SCREENSHOT_DIR,'duel-keyboard.png'),fullPage:false});}
 }finally{clearInterval(tick);await browser.close();for(const s of sockets)s.terminate();wsServer.close();server.closeAllConnections();await new Promise(resolve=>server.close(resolve));}
})().catch(error=>{console.error(error);process.exitCode=1;clearInterval(tick);for(const s of sockets)s.terminate();wsServer.close();server.closeAllConnections();server.close();});
