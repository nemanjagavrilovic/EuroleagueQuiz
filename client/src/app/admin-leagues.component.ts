import {ChangeDetectionStrategy,Component,DestroyRef,inject,signal} from '@angular/core';
import {CommonModule} from '@angular/common';
import {FormsModule} from '@angular/forms';
import {HttpClient,HttpErrorResponse} from '@angular/common/http';
import {RouterLink} from '@angular/router';
import {finalize,Subscription} from 'rxjs';
import {environment} from '../environments/environment';
import {ConfirmationModalService} from './shared/confirmation-modal/confirmation-modal.service';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
interface AdminLeague {id:string;name:string;ownerName:string;ownerDeleted:boolean;createdAtUtc:string;memberCount:number;games:string[];}
interface AdminLeaguesPage {items:AdminLeague[];page:number;totalPages:number;totalCount:number;totalLeagues:number;uniqueMembers:number;memberships:number;deletedOwnerLeagues:number;}
@Component({selector:'app-admin-leagues',standalone:true,imports:[CommonModule,FormsModule,RouterLink],templateUrl:'./admin-leagues.component.html',styleUrl:'./admin-leagues.component.css',changeDetection:ChangeDetectionStrategy.OnPush})
export class AdminLeaguesComponent {
 private readonly http=inject(HttpClient);private readonly confirm=inject(ConfirmationModalService);private readonly destroy=inject(DestroyRef);private read?:Subscription;
 private readonly url=environment.apiUrl.replace(/\/+$/,'')+'/admin/leagues';private destroyed=false;
 readonly result=signal<AdminLeaguesPage|null>(null);readonly loading=signal(false);readonly deleting=signal<string|null>(null);readonly error=signal('');readonly message=signal('');search='';private appliedSearch='';
 constructor(){this.destroy.onDestroy(()=>{this.destroyed=true;this.read?.unsubscribe();});this.load();}
 load(page=1){this.read?.unsubscribe();this.loading.set(true);this.error.set('');this.read=this.http.get<AdminLeaguesPage>(this.url,{params:{page,search:this.appliedSearch}}).pipe(finalize(()=>this.loading.set(false))).subscribe({next:data=>this.result.set(data),error:(e:HttpErrorResponse)=>this.error.set(e.error?.message||'Leagues could not be loaded.')});}
 searchLeagues(){this.appliedSearch=this.search.trim();this.message.set('');this.load();}
 async deleteLeague(league:AdminLeague){
  if(this.deleting())return;
  if(!await this.confirm.confirm({title:'Delete league as administrator?',message:`Permanently delete ${league.name}, owned by ${league.ownerName}, for all members? Its game selection, table and memberships will be removed. Member accounts, saved game results, global points and other leagues stay saved. This cannot be undone.`,confirmLabel:'Delete league',tone:'danger'}))return;
  if(this.destroyed||this.deleting())return;this.deleting.set(league.id);this.error.set('');this.message.set('');
  this.http.delete<{message:string}>(this.url+'/'+encodeURIComponent(league.id)).pipe(finalize(()=>this.deleting.set(null)),takeUntilDestroyed(this.destroy)).subscribe({next:response=>{this.message.set(response.message);this.load(this.result()?.page||1);},error:(e:HttpErrorResponse)=>this.error.set(e.error?.message||'The league could not be deleted.')});
 }
}
