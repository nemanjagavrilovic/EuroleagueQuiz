import { CommunityReport,metricsCsv,dailyChart } from './community-report.model';
import { storedZip } from '../shared/downloads/stored-zip';

export async function communityGraphic(report: CommunityReport): Promise<Blob> {
  await document.fonts.ready;
  // Keep every date readable in the image: longer periods use consecutive panels of up to 30 days.
  const chunks = Array.from({length: Math.max(1, Math.ceil(report.daily.length / 30))}, (_, index) => report.daily.slice(index * 30, (index + 1) * 30));
  const chartExtra = 80 + (chunks.length - 1) * 270;
  const canvas=document.createElement('canvas');canvas.width=1080;canvas.height=1350 + chartExtra;
  const c=canvas.getContext('2d');if(!c)throw new Error('Image export is unavailable in this browser.');
  const colors={page:'#07131f',surface:'#0d1d2b',line:'#263b4d',muted:'#a8bdcf',text:'#f2f6fa',accent:'#ff8a32'};
  const rect=(x:number,y:number,w:number,h:number,r:number,fill:string)=>{c.fillStyle=fill;c.beginPath();c.roundRect(x,y,w,h,r);c.fill();};
  const text=(value:string,x:number,y:number,size:number,color=colors.text,weight=700,max=936)=>{
    c.textAlign='left';c.textBaseline='middle';c.font=`${weight} ${size}px "DM Sans",sans-serif`;
    while(c.measureText(value).width>max&&size>12)c.font=`${weight} ${--size}px "DM Sans",sans-serif`;
    c.fillStyle=color;c.fillText(value,x,y);
  };
  c.fillStyle=colors.page;c.fillRect(0,0,1080,canvas.height);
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
  const peak=Math.max(0,...report.daily.map(day=>day.gameRuns));
  chunks.forEach((days,index)=>{
    const offset=527+index*270;
    rect(72,offset,936,260,14,colors.surface);
    const plot=dailyChart(days,936,260,peak);
    c.save();c.translate(72,offset);
    c.lineWidth=1;
    for(const tick of plot.ticks){
      c.beginPath();c.moveTo(plot.left,tick.y);c.lineTo(plot.right,tick.y);c.strokeStyle=colors.line;c.stroke();
      c.font='14px "DM Sans",sans-serif';c.fillStyle=colors.muted;c.textAlign='right';c.textBaseline='middle';c.fillText(tick.value.toLocaleString('en-US'),plot.left-10,tick.y);
    }
    c.beginPath();c.moveTo(plot.left,plot.top);c.lineTo(plot.left,plot.bottom);c.strokeStyle=colors.line;c.stroke();
    c.beginPath();plot.points.forEach((point,i)=>{if(i)c.lineTo(point.x,point.y);else c.moveTo(point.x,point.y);});c.strokeStyle=colors.accent;c.lineWidth=4;c.stroke();
    for(const point of plot.points){
      c.beginPath();c.arc(point.x,point.y,3,0,Math.PI*2);c.fillStyle=colors.accent;c.fill();
      c.beginPath();c.moveTo(point.x,plot.bottom);c.lineTo(point.x,plot.bottom+5);c.lineWidth=1;c.strokeStyle=colors.line;c.stroke();
      c.save();c.translate(point.x,plot.bottom+16);c.rotate(-Math.PI*55/180);c.font='14px "DM Sans",sans-serif';c.fillStyle=colors.muted;c.textAlign='right';c.textBaseline='middle';c.fillText(point.label,0,0);c.restore();
    }
    text('Runs',12,12,13,colors.muted,500);
    text('Day/month · UTC',plot.right-120,250,13,colors.muted,500,140);
    c.restore();
  });
  // Keep the remaining report content below all daily chart panels.
  c.save();c.translate(0,chartExtra);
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
  c.restore();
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
