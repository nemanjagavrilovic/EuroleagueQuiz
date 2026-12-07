import { ChangeDetectionStrategy,Component,OnDestroy,inject,signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { finalize,Subscription } from 'rxjs';
import { AdminAuditLogsService } from '../admin-audit-logs.service';
import { CommunityReport,trendPoints } from './community-report.model';
import { communityReportZip } from './community-report-export';

@Component({selector:'app-admin-community-report',standalone:true,imports:[CommonModule],
  templateUrl:'./admin-community-report.component.html',styleUrl:'./admin-community-report.component.css',changeDetection:ChangeDetectionStrategy.OnPush})
export class AdminCommunityReportComponent implements OnDestroy {
  private readonly api=inject(AdminAuditLogsService);
  private request?:Subscription;
  private destroyed=false;
  readonly report=signal<CommunityReport|null>(null);
  readonly loading=signal(false);
  readonly downloading=signal(false);
  readonly error=signal('');
  readonly post=signal('');
  days=30;
  constructor(){this.load();}
  load():void {
    if(this.downloading())return;
    this.request?.unsubscribe();this.report.set(null);this.loading.set(true);this.error.set('');
    this.request=this.api.getCommunityReport(this.days).pipe(finalize(()=>this.loading.set(false))).subscribe({
      next:value=>{this.report.set(value);this.post.set(value.postText);},
      error:()=>this.error.set('The community report could not be loaded. Try again.')
    });
  }
  selectPeriod(event:Event):void {const days=Number((event.target as HTMLSelectElement).value);if([7,30,90].includes(days)){this.days=days;this.load();}}
  get points():Array<{x:number;y:number}>{return trendPoints(this.report()?.daily??[]);}
  get trend():string{return this.points.map((p,i)=>`${i?'L':'M'}${p.x},${p.y}`).join(' ');}
  get maximum():number{return Math.max(0,...(this.report()?.daily.map(day=>day.gameRuns)??[]));}
  width(count:number):number{return count/Math.max(1,...(this.report()?.games.map(game=>game.gameRuns)??[]))*100;}
  editPost(event:Event):void{this.post.set((event.target as HTMLTextAreaElement).value);}
  async download():Promise<void>{
    const report=this.report();if(!report||this.downloading())return;
    this.downloading.set(true);this.error.set('');
    try{
      const blob=await communityReportZip(report,this.post());if(this.destroyed)return;
      const url=URL.createObjectURL(blob);const anchor=document.createElement('a');anchor.href=url;
      anchor.download=`pick-and-roll-linkedin-${report.fromDate}-${report.toDate}.zip`;document.body.append(anchor);anchor.click();anchor.remove();
      setTimeout(()=>URL.revokeObjectURL(url),1000);
    }catch{if(!this.destroyed)this.error.set('The report could not be downloaded. Try again.');}
    finally{if(!this.destroyed)this.downloading.set(false);}
  }
  ngOnDestroy():void{this.destroyed=true;this.request?.unsubscribe();}
}
