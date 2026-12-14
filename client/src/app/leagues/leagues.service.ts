import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { environment } from '../../environments/environment';
import { LeaderboardResponse } from '../data-api.service';
export interface League { id:string; name:string; startsOn:string; createdAtUtc:string; games:string[]; memberCount:number; isOwner:boolean; canEditGames:boolean; eligibleFrom:string; }
export interface LeaguePage { items:League[]; page:number; totalPages:number; totalCount:number; }
export interface LeagueAccess { league:League; accessCode:string; }
export interface LeagueMember { userId?:string|null; displayName:string; isOwner:boolean; isCurrentUser:boolean; joinedOn:string; eligibleFrom:string; }
export interface LeagueMembers { items:LeagueMember[]; page:number; totalPages:number; totalCount:number; }
export const LEAGUE_GAMES=[
 {id:'grid',name:'Player Grid',art:'grid',description:'Two clubs. One player. Connect all nine squares.'},
 {id:'team-history',name:'Team History',art:'history',description:'Identify a player from four career clubs.'},
 {id:'missing-club',name:'Missing Club',art:'missing',description:'Find the club missing from a player’s career.'},
 {id:'career-order',name:'Career Order',art:'order',description:'Put the clubs in the correct transfer order.'},
 {id:'mystery-player',name:'Mystery Player',art:'mystery',description:'Five clues. How soon can you name the player?'},
 {id:'five-player',name:'Starting Five',art:'five',description:'Five rounds. Five names. 24 seconds per club.'},
 {id:'higher-lower',name:'Higher or Lower',art:'higher-lower',description:'Read the season number. Make your call.'}
];
export function leagueGameRoute(game:string,level='normal'):string[] {return game==='grid'?['/grid',level]:game==='team-history'?['/team-history']:['/game',game];}
@Injectable({providedIn:'root'})
export class LeaguesService {
 private readonly http=inject(HttpClient);private readonly url=environment.apiUrl.replace(/\/+$/,'')+'/leagues';
 list(page=1){return this.http.get<LeaguePage>(this.url,{params:{page}});}
 get(id:string){return this.http.get<League>(`${this.url}/${encodeURIComponent(id)}`);}
 create(name:string,games:string[]){return this.http.post<LeagueAccess>(this.url,{name,games});}
 join(id:string,code:string){return this.http.post<League>(`${this.url}/${encodeURIComponent(id)}/join`,{code});}
 transferOwnership(id:string,newOwnerId:string){return this.http.put<League>(`${this.url}/${encodeURIComponent(id)}/owner`,{newOwnerId});}
 updateName(id:string,name:string){return this.http.put<League>(`${this.url}/${encodeURIComponent(id)}/name`,{name});}
 delete(id:string){return this.http.delete<{message:string}>(`${this.url}/${encodeURIComponent(id)}`);}
 leave(id:string){return this.http.post<{message:string}>(`${this.url}/${encodeURIComponent(id)}/leave`,{});}
 rotate(id:string){return this.http.post<LeagueAccess>(`${this.url}/${encodeURIComponent(id)}/access-code`,{});}
 updateGames(id:string,games:string[]){return this.http.put<League>(`${this.url}/${encodeURIComponent(id)}/games`,{games});}
 removeMember(id:string,memberId:string){return this.http.delete<{message:string}>(`${this.url}/${encodeURIComponent(id)}/members/${encodeURIComponent(memberId)}`);}
 members(id:string,page=1){return this.http.get<LeagueMembers>(`${this.url}/${encodeURIComponent(id)}/members`,{params:{page}});}
 leaderboard(id:string,period:string,game:string,page=1){return this.http.get<LeaderboardResponse>(`${this.url}/${encodeURIComponent(id)}/leaderboard`,{params:{period,game,page}});}
}
