export interface CommunityDay { date: string; gameRuns: number; }
export interface CommunityGame { game: string; name: string; gameRuns: number; share: number; }
export interface CommunityReport {
  fromDate: string; toDate: string; generatedAtUtc: string; periodLabel: string;
  totalGameRuns: number; newVerifiedAccounts: number; guestIdentities: number; gameModes: number;
  audience: { registeredGameStarts: number; guestGameStarts: number; totalGameStarts: number; registeredShare: number; guestShare: number; };
  daily: CommunityDay[]; games: CommunityGame[]; mostPlayed: string[]; notes: string[]; postText: string;
}
export function trendPoints(daily: readonly CommunityDay[],width=720,height=190,padding=22): Array<{x:number;y:number}> {
  const maximum=Math.max(1,...daily.map(day=>day.gameRuns));
  return daily.map((day,index)=>({x:padding+(daily.length<2?(width-padding*2)/2:index/(daily.length-1)*(width-padding*2)),
    y:height-padding-day.gameRuns/maximum*(height-padding*2)}));
}
export function dailyChart(daily: readonly CommunityDay[], width = Math.max(480, daily.length * 30 + 82), height = 300, maximum?: number) {
  const max = Math.max(1, maximum ?? Math.max(0, ...daily.map(day => day.gameRuns)));
  const roughStep = max / 4;
  const magnitude = 10 ** Math.floor(Math.log10(roughStep));
  const step = Math.max(1, [1, 2, 5, 10].find(value => value * magnitude >= roughStep)! * magnitude);
  const ceiling = Math.ceil(max / step) * step;
  const left = 60, right = width - 22, top = 22, bottom = height - 80;
  const y = (value: number) => bottom - value / ceiling * (bottom - top);
  const points = daily.map((day, index) => ({
    x: daily.length < 2 ? (left + right) / 2 : left + index / (daily.length - 1) * (right - left),
    y: y(day.gameRuns), date: day.date, label: day.date.slice(8, 10) + '/' + day.date.slice(5, 7), value: day.gameRuns
  }));
  const ticks = Array.from({length: Math.round(ceiling / step) + 1}, (_, index) => ({value: index * step, y: y(index * step)}));
  return {width, height, left, right, top, bottom, points, ticks,
    path: points.map((point, index) => `${index ? 'L' : 'M'}${point.x},${point.y}`).join(' ')};
}

export function metricsCsv(report: CommunityReport): string {
  const row=(values: Array<string|number>)=>values.map(value=>'"'+String(value).replace(/"/g,'""')+'"').join(',');
  const rows: Array<Array<string|number>>=[['Metric','Date','Game','Value'],['Recorded game runs','','',report.totalGameRuns],
    ['New verified accounts','','',report.newVerifiedAccounts],['Guest browser/app identities','','',report.guestIdentities]];
  rows.push(['Audited registered game starts','','',report.audience.registeredGameStarts],
    ['Audited guest game starts','','',report.audience.guestGameStarts],
    ['Audited total game starts','','',report.audience.totalGameStarts],
    ['Audited registered share (%)','','',report.audience.registeredShare],
    ['Audited guest share (%)','','',report.audience.guestShare]);
  for(const day of report.daily)rows.push(['Daily game runs',day.date,'',day.gameRuns]);
  for(const game of report.games)rows.push(['Game runs','',game.name,game.gameRuns]);
  return rows.map(row).join('\r\n')+'\r\n';
}
