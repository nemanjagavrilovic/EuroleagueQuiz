import { AuthService } from '../auth.service';
import { connectDuel } from './duel-live';
import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { environment } from '../../environments/environment';
import { AuthSessionStore } from '../auth-session.store';
import { Team } from '../data-api.service';
export interface DuelPerson { id:string; name:string; sign:string; connected:boolean; ready:boolean; rematch:boolean; timeouts:number; recoverySeconds:number; }
export interface DuelView {
 drawOfferId?:string|null;drawOfferedBy?:string|null;drawDeclinedBy?:string|null;lastDrawOfferId?:string|null;canOfferDraw?:boolean;
 id:string; revision:number; difficulty:string; phase:string; serverTimeUtc:string; expiresAtUtc:string; hostId:string; opponentId:string|null;
 players:DuelPerson[]; candidates:DuelPerson[]; grid:{rowTeams:Team[];columnTeams:Team[]}|null;
 cells:{index:number;sign:string|null;playerName:string|null}[];matchId:string|null;turnUserId:string|null;turn:number;
 deadlineUtc:string|null;remainingSeconds:number;winnerId:string|null;outcome:string|null;message:string|null;inviteToken?:string;rematchDeclinedBy?:string|null;
}
export interface DuelHistoryPage {items:DuelHistory[];page:number;pageSize:number;totalCount:number;}
export interface DuelHistory {opponentName:string;id:string;roomId:string;hostId:string;opponentId:string;winnerId:string|null;outcome:string;difficulty:string;finishedAtUtc:string;}
@Injectable({providedIn:'root'})
export class DuelService {
 private session=inject(AuthService);private http=inject(HttpClient);private auth=inject(AuthSessionStore);private base=environment.apiUrl.replace(/\/+$/,'');
 create(difficulty:string,commandId:string){return firstValueFrom(this.http.post<DuelView>(this.base+'/duels',{difficulty,commandId}));}
 get(id:string){return firstValueFrom(this.http.get<DuelView>(this.base+'/duels/'+id));}
 command(id:string,command:object){return firstValueFrom(this.http.post<DuelView>(this.base+'/duels/'+id+'/commands',command));}
 history(page:number){return firstValueFrom(this.http.get<DuelHistoryPage>(this.base+'/duels/history/page',{params:{page}}));}
 connect(id:string,onChange:()=>void,onStatus:(connected:boolean)=>void):()=>void {
  return connectDuel(this.base,()=>this.auth.accessToken,id,onChange,onStatus,()=>this.session.ensureLiveSession());
 }
}
