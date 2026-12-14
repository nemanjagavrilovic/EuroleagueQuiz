import { CommonModule } from '@angular/common';
import { Component, DestroyRef, Input, OnChanges, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subscription } from 'rxjs';
import { League, LeaguesService } from './leagues.service';
import { AuthService } from '../auth.service';

@Component({selector:'app-league-game-context',standalone:true,imports:[CommonModule,RouterLink],
 template:`<aside class="league-context" *ngIf="league() as current"><div><span>YOUR LEAGUE</span><strong>{{ current.name }}</strong><p>Today’s saved Ranked score counts immediately, globally and in this league. No extra attempt is created.</p></div><nav aria-label="League navigation"><a [routerLink]="['/leagues',current.id]">League games</a><a [routerLink]="['/leagues',current.id]" [queryParams]="{tab:'table'}">League table →</a></nav></aside>`,
 styles:[`:host{display:block}.league-context{display:flex;justify-content:space-between;gap:16px;padding:12px 15px;margin-bottom:16px;background:var(--surface);border:1px solid var(--selected-border);border-radius:10px}.league-context span{display:block;color:var(--accent-soft);font-size:9px;letter-spacing:.1em;font-weight:800}.league-context strong{font-size:13px}.league-context p{margin:4px 0 0;color:var(--muted);font-size:11px;line-height:1.6}.league-context nav{display:flex;flex-wrap:wrap;align-items:center;gap:12px;flex-shrink:0}.league-context a{color:var(--accent-soft);font-size:11px;font-weight:700;text-decoration:none}@media(max-width:600px){.league-context{flex-direction:column;gap:8px;padding:10px 12px}.league-context p{font-size:10px}.league-context nav{gap:16px}}`]})
export class LeagueGameContextComponent implements OnChanges {
 @Input()game='';private readonly api=inject(LeaguesService);private readonly route=inject(ActivatedRoute);private readonly auth=inject(AuthService);private readonly destroy=inject(DestroyRef);
 readonly league=signal<League|null>(null);private request?:Subscription;
 constructor(){this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroy)).subscribe(()=>{if(this.game)this.load();});}
 ngOnChanges():void {this.load();}
 private load():void {
  this.request?.unsubscribe();this.league.set(null);
  const id=this.route.snapshot.queryParamMap.get('league');
  if(!this.auth.user()||this.route.snapshot.queryParamMap.get('mode')!=='ranked'||!id||! /^[0-9a-f-]{36}$/i.test(id))return;
  this.request=this.api.get(id).pipe(takeUntilDestroyed(this.destroy)).subscribe({next:league=>{if(league.games.includes(this.game))this.league.set(league);},error:()=>this.league.set(null)});
 }
}
