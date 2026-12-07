import { CommunityReport,metricsCsv,trendPoints } from './community-report.model';
import { storedZip } from '../shared/downloads/stored-zip';

export async function communityGraphic(report: CommunityReport): Promise<Blob> {
  await document.fonts.ready;
  const canvas=document.createElement('canvas');canvas.width=1080;canvas.height=1350;
  const c=canvas.getContext('2d');if(!c)throw new Error('Image export is unavailable in this browser.');
  const colors={page:'#07131f',surface:'#0d1d2b',line:'#263b4d',muted:'#a8bdcf',text:'#f2f6fa',accent:'#ff8a32'};
  const rect=(x:number,y:number,w:number,h:number,r:number,fill:string)=>{c.fillStyle=fill;c.beginPath();c.roundRect(x,y,w,h,r);c.fill();};
  const text=(value:string,x:number,y:number,size:number,color=colors.text,weight=700,max=936)=>{
    c.textAlign='left';c.textBaseline='middle';c.font=`${weight} ${size}px "DM Sans",sans-serif`;
    while(c.measureText(value).width>max&&size>12)c.font=`${weight} ${--size}px "DM Sans",sans-serif`;
    c.fillStyle=color;c.fillText(value,x,y);
  };
  c.fillStyle=colors.page;c.fillRect(0,0,1080,1350);
  // Existing same-origin branding only. A text wordmark remains if the SVG cannot load.
  try { const logo=new Image();logo.src=new URL('assets/branding/pick-and-roll-hoop-badge.svg',document.baseURI).href;await logo.decode();c.drawImage(logo,72,60,68,68);text('PICK & ROLL',157,96,42); }
  catch { text('PICK & ROLL',72,96,42); }
  text('COMMUNITY SNAPSHOT',72,193,48,colors.text,800);
  text(report.periodLabel+' · UTC',72,249,25,colors.muted,500);
  const stats=[{value:report.totalGameRuns,one:'GAME RUNS',two:'RECORDED'},
    {value:report.newVerifiedAccounts,one:'NEW VERIFIED',two:'ACCOUNTS'},
    {value:report.guestIdentities,one:'GUEST',two:'IDENTITIES'}];
  stats.forEach((stat,index)=>{const x=72+index*318;rect(x,292,300,155,16,colors.surface);text(stat.value.toLocaleString('en-US'),x+20,344,58,colors.accent,800,260);text(stat.one,x+20,398,19,colors.muted,700,260);text(stat.two,x+20,423,19,colors.muted,700,260);});
  text('Recorded game runs by day',72,495,26);
  text('Peak: '+Math.max(0,...report.daily.map(day=>day.gameRuns)).toLocaleString('en-US')+' / day',800,495,18,colors.muted,500,208);
  rect(72,527,936,190,14,colors.surface);
  const points=trendPoints(report.daily,892,166,14);c.beginPath();points.forEach((point,index)=>{if(index)c.lineTo(point.x+94,point.y+539);else c.moveTo(point.x+94,point.y+539);});c.strokeStyle=colors.accent;c.lineWidth=4;c.stroke();
  text(report.fromDate,72,742,18,colors.muted,500);text(report.toDate,870,742,18,colors.muted,500,138);
  text('Games players chose',72,793,26);
  const max=Math.max(1,...report.games.map(game=>game.gameRuns));
  report.games.forEach((game,index)=>{const y=838+index*39;text(game.name,72,y,20,colors.text,600,267);rect(350,y-6,550,12,6,colors.line);if(game.gameRuns)rect(350,y-6,550*game.gameRuns/max,12,6,colors.accent);text(game.gameRuns.toLocaleString('en-US'),922,y,20,colors.text,700,90);});
  const leader=report.mostPlayed.length===0?'No game runs recorded in this period.' : report.mostPlayed.length===1?'Most played: '+report.mostPlayed[0] : 'Joint favourites: '+report.mostPlayed.length+' games';
  text(leader,72,1120,27,colors.accent,800);
  text('AUDITED GAME STARTS BY PLAYER TYPE',72,1163,17,colors.muted,700);
  const audience=report.audience;
  text('Registered: '+audience.registeredGameStarts.toLocaleString('en-US')+' ('+audience.registeredShare+'%)',72,1200,23,colors.accent,700,450);
  text('Guests: '+audience.guestGameStarts.toLocaleString('en-US')+' ('+audience.guestShare+'%)',558,1200,23,colors.text,700,450);
  text('pickandroll.io',72,1255,38,colors.text,800);
  text('Audit starts differ from saved runs; guest-to-account handovers can appear in both.',72,1296,15,colors.muted,500);
  text('Aggregate data only. Tracking coverage and definitions are in report-notes.txt.',72,1323,15,colors.muted,500);
  return new Promise((resolve,reject)=>canvas.toBlob(blob=>blob?resolve(blob):reject(new Error('Could not export the report image.')),'image/png'));
}

export async function communityReportZip(report: CommunityReport,postText=report.postText): Promise<Blob> {
  const encoder=new TextEncoder();const png=await communityGraphic(report);
  const notes=`Pick & Roll community report\nPeriod: ${report.periodLabel} (UTC)\nGenerated: ${report.generatedAtUtc}\n\n`+
    'Upload linkedin-graphic.png and paste linkedin-post.txt into LinkedIn. Nothing is automatically published.\n\n'+report.notes.map(note=>'• '+note).join('\n');
  const bytes=storedZip([{name:'linkedin-post.txt',data:encoder.encode(postText)},
    {name:'linkedin-graphic.png',data:new Uint8Array(await png.arrayBuffer())},
    {name:'metrics.csv',data:encoder.encode(metricsCsv(report))},{name:'report-notes.txt',data:encoder.encode(notes)}],new Date(report.generatedAtUtc));
  return new Blob([bytes],{type:'application/zip'});
}
