import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { Subscription, finalize } from 'rxjs';
import { environment } from '../environments/environment';

interface PopularPlayer { rank:number; player:{id:number;displayName:string;nationality:string|null}; selections:number; }
interface PopularPlayersPage { period:string; fromDate:string|null; toDate:string; trackingStartedAtUtc:string|null; totalSelections:number; totalPlayers:number; page:number; totalPages:number; items:PopularPlayer[]; }
@Component({selector:'app-popular-players',standalone:true,imports:[CommonModule,RouterLink],templateUrl:'./popular-players.component.html',styleUrl:'./popular-players.component.css',changeDetection:ChangeDetectionStrategy.OnPush})
export class PopularPlayersComponent implements OnInit {
 private readonly http=inject(HttpClient);private request?:Subscription;
 readonly loading=signal(false);readonly error=signal('');readonly data=signal<PopularPlayersPage|null>(null);
 readonly periods=[{id:'today',label:'Today'},{id:'week',label:'This week'},{id:'month',label:'This month'},{id:'all-time',label:'All time'}];
 period='week';
 constructor(){inject(DestroyRef).onDestroy(()=>this.request?.unsubscribe());}
 ngOnInit(){this.load();}
 selectPeriod(period:string){if(period===this.period)return;this.period=period;this.data.set(null);this.load();}
 load(page=1){
  this.request?.unsubscribe();this.loading.set(true);this.error.set('');
  this.request=this.http.get<PopularPlayersPage>(environment.apiUrl.replace(/\/+$/,'')+'/players/popular',{params:{period:this.period,page}}).pipe(finalize(()=>this.loading.set(false))).subscribe({next:data=>this.data.set(data),error:()=>this.error.set('Player activity could not be loaded. Please try again.')});
 }
}
