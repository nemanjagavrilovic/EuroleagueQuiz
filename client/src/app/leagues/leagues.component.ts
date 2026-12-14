import { DOCUMENT, CommonModule } from '@angular/common';
import { ChangeDetectionStrategy, ChangeDetectorRef, Component, DestroyRef, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { Subscription, finalize } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { GameArtComponent } from '../game-art.component';
import { LeaderboardEntry, LeaderboardResponse } from '../data-api.service';
import { ConfirmationModalService } from '../shared/confirmation-modal/confirmation-modal.service';
import { League, LeagueAccess, LeagueMember, LeagueMembers, LeaguePage, LeaguesService, LEAGUE_GAMES, leagueGameRoute } from './leagues.service';
@Component({selector:'app-leagues',standalone:true,imports:[CommonModule,FormsModule,RouterLink,GameArtComponent],templateUrl:'./leagues.component.html',styleUrl:'./leagues.component.css',changeDetection:ChangeDetectionStrategy.OnPush})
export class LeaguesComponent implements OnInit {
 private readonly api=inject(LeaguesService);private readonly route=inject(ActivatedRoute);private readonly router=inject(Router);
 private readonly detector=inject(ChangeDetectorRef);private readonly destroy=inject(DestroyRef);private readonly doc=inject(DOCUMENT);
 private readonly confirmations=inject(ConfirmationModalService);private request?:Subscription;
 readonly games=LEAGUE_GAMES;readonly levels=['Easy','Normal','Hard','Legend'];readonly destination=leagueGameRoute;
 readonly tabs=[{id:'games',label:'Today’s games'},{id:'table',label:'League table'},{id:'members',label:'Members'},{id:'rules',label:'Rules'}];
 readonly periods=[{id:'today',label:'Today'},{id:'week',label:'This week'},{id:'month',label:'This month'},{id:'all-time',label:'All time'}];
 screen='list';league:League|null=null;list:LeaguePage|null=null;members:LeagueMembers|null=null;board:LeaderboardResponse|null=null;
 loading=false;busy=false;error='';message='';tab='games';period='today';filterGame='all';step=1;level='Normal';editing=false;
 leagueName='';
 name='';selectedGames=this.games.map(g=>g.id);joinId='';code='';issued:LeagueAccess|null=null;joinFromLink=false;
 private destroyed=false;
 constructor(){this.destroy.onDestroy(()=>{this.destroyed=true;this.request?.unsubscribe();this.issued=null;});}
 private id='';private listPage=1;private memberPage=1;private boardPage=1;
 get visibleGames(){return this.games.filter(g=>this.league?.games.includes(g.id));}
 get inviteLink(){const id=this.issued?.league.id??this.league?.id;return id?new URL('/leagues/join/'+id,this.doc.baseURI).href:'';}
 get displayedCode(){return this.issued?.league.id===(this.league?.id??this.issued?.league.id)?this.issued?.accessCode??'':'';}
 get currentUserOutsidePage():LeaderboardEntry|null{return this.board?.currentUser&&!this.board.entries.some(e=>e.isCurrentUser)?this.board.currentUser:null;}
 ngOnInit():void {this.route.paramMap.pipe(takeUntilDestroyed(this.destroy)).subscribe(params=>{
   this.request?.unsubscribe();this.loading=false;this.issued=null;this.code='';this.error='';this.message='';this.league=null;this.leagueName='';this.editing=false;
   this.screen=this.route.snapshot.data['screen']??'list';this.id=params.get('id')??'';
   if(this.screen==='join'){this.joinId=this.id;this.joinFromLink=!!this.id;}
   else if(this.screen==='detail'){this.tab=this.tabs.some(t=>t.id===this.route.snapshot.queryParamMap.get('tab'))?this.route.snapshot.queryParamMap.get('tab')!:'games';this.loadDetail();}
   else if(this.screen==='list')this.loadList(1);
 });}
 private finishRead=()=>{this.loading=false;this.detector.markForCheck();};
 private finishWrite=()=>{this.busy=false;this.detector.markForCheck();};
 private fail=(e:HttpErrorResponse)=>{this.error=e.error?.message||(e.status===429?'Too many attempts. Please wait a minute and try again.':'The request could not be completed. Please try again.');this.detector.markForCheck();};
 loadList(page=this.listPage):void {this.request?.unsubscribe();this.listPage=page;this.loading=true;this.error='';this.request=this.api.list(page).pipe(finalize(this.finishRead),takeUntilDestroyed(this.destroy)).subscribe({next:list=>this.list=list,error:this.fail});}
 loadDetail():void {this.request?.unsubscribe();this.loading=true;this.error='';this.request=this.api.get(this.id).pipe(finalize(()=>{this.loading=false;this.detector.markForCheck();}),takeUntilDestroyed(this.destroy)).subscribe({next:league=>{this.league=league;this.leagueName=league.name;this.selectedGames=[...league.games];this.loadTab();},error:this.fail});}
 selectTab(tab:string):void {if(this.busy||!this.league)return;this.tab=tab;this.message='';this.error='';this.loadTab();}
 loadTab():void {
  if(!this.league)return;this.request?.unsubscribe();this.loading=false;this.error='';
  if(this.tab==='table'){this.board=null;this.loading=true;this.request=this.api.leaderboard(this.league.id,this.period,this.filterGame,this.boardPage).pipe(finalize(this.finishRead),takeUntilDestroyed(this.destroy)).subscribe({next:board=>{this.board=board;this.boardPage=board.page;},error:this.fail});}
  else if(this.tab==='members'){this.members=null;this.loading=true;this.request=this.api.members(this.league.id,this.memberPage).pipe(finalize(this.finishRead),takeUntilDestroyed(this.destroy)).subscribe({next:members=>{this.members=members;this.memberPage=members.page;},error:this.fail});}
 }
 changePeriod(period:string){this.period=period;this.boardPage=1;this.loadTab();}changeGame(){this.boardPage=1;this.loadTab();}
 boardPagination(delta:number){if(!this.board||this.loading)return;this.boardPage=Math.max(1,Math.min(this.board.totalPages,this.board.page+delta));this.loadTab();}
 membersPagination(delta:number){if(!this.members||this.loading)return;this.memberPage=Math.max(1,Math.min(this.members.totalPages,this.members.page+delta));this.loadTab();}
 listPagination(delta:number){if(!this.list||this.loading)return;this.loadList(Math.max(1,Math.min(this.list.totalPages,this.list.page+delta)));}
 toggleGame(game:string){this.selectedGames=this.selectedGames.includes(game)?this.selectedGames.filter(x=>x!==game):[...this.selectedGames,game];}
 nextStep(){this.error='';this.name=this.name.trim();if(this.name.length<3||this.name.length>60){this.error='Use a league name of 3–60 characters.';return;}this.step=2;}
 create():void {if(this.busy)return;if(!this.selectedGames.length){this.error='Choose at least one game.';return;}this.busy=true;this.error='';this.api.create(this.name.trim(),this.selectedGames).pipe(finalize(this.finishWrite),takeUntilDestroyed(this.destroy)).subscribe({next:result=>{this.issued=result;this.league=result.league;},error:(e:HttpErrorResponse)=>{if(e.status===409)this.step=1;this.fail(e);}});}
 private parseLeagueId():string|null {let value=this.joinId.trim();try{if(value.includes('://'))value=new URL(value).pathname.split('/').filter(Boolean).at(-1)??'';}catch{return null;}return /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value)?value:null;}
 join():void {if(this.busy)return;const id=this.parseLeagueId();const code=this.code.trim().toUpperCase();if(!id||! /^(?:[A-Z0-9]{6}|[A-Z0-9]{12})$/.test(code)){this.error='Enter a valid invitation link or league ID and its 6-character access code (or an existing 12-character code).';return;}this.busy=true;this.error='';this.api.join(id,code).pipe(finalize(this.finishWrite),takeUntilDestroyed(this.destroy)).subscribe({next:league=>{this.code='';void this.router.navigate(['/leagues',league.id]);},error:this.fail});}
 renameLeague():void {
  if(this.busy||!this.league?.isOwner)return;
  const name=this.leagueName.trim();const leagueId=this.league.id;
  this.error='';this.message='';
  if(name.length<3||name.length>60||/[\u0000-\u001f\u007f-\u009f]/.test(name)){this.error='Use a league name of 3–60 characters.';return;}
  if(name===this.league.name)return;
  this.busy=true;
  this.api.updateName(leagueId,name).pipe(finalize(this.finishWrite),takeUntilDestroyed(this.destroy)).subscribe({next:league=>{if(this.league?.id!==leagueId)return;this.league=league;this.leagueName=league.name;if(this.issued?.league.id===leagueId)this.issued={...this.issued,league};this.message='League name updated.';},error:this.fail});
 }
 async deleteLeague():Promise<void> {
  if(this.busy||!this.league?.isOwner)return;
  const leagueId=this.league.id;
  if(!await this.confirmations.confirm({title:'Delete league permanently?',message:`Delete ${this.league.name} for all members? Its table, game selection and memberships will be permanently removed, and invitation links will stop working. All member accounts, game results, global points and other leagues stay saved. This cannot be undone.`,confirmLabel:'Delete league',tone:'danger'}))return;
  if(this.destroyed||this.busy||this.league?.id!==leagueId||!this.league.isOwner)return;
  this.busy=true;this.error='';this.message='';
  this.api.delete(leagueId).pipe(finalize(this.finishWrite),takeUntilDestroyed(this.destroy)).subscribe({next:()=>{if(this.league?.id!==leagueId)return;this.league=null;this.members=null;this.board=null;this.issued=null;void this.router.navigate(['/leagues']);},error:this.fail});
 }
 async leaveLeague():Promise<void> {
  if(this.busy||!this.league||this.league.isOwner)return;
  const leagueId=this.league.id;
  if(!await this.confirmations.confirm({title:'Leave league?',message:`Leave ${this.league.name}? You will lose access to this league and your results will be removed from its table. Your account, global points and other leagues stay saved. You will need the invitation link and current access code to join again.`,confirmLabel:'Leave league',tone:'danger'}))return;
  if(this.destroyed||this.busy||this.league?.id!==leagueId||this.league.isOwner)return;
  this.busy=true;this.error='';this.message='';
  this.api.leave(leagueId).pipe(finalize(this.finishWrite),takeUntilDestroyed(this.destroy)).subscribe({next:()=>{if(this.league?.id!==leagueId)return;this.league=null;this.members=null;this.board=null;this.issued=null;void this.router.navigate(['/leagues']);},error:this.fail});
 }
 async transferOwnership(member:LeagueMember):Promise<void> {
  if(this.busy||!this.league?.isOwner||member.isOwner||member.isCurrentUser||!member.userId)return;
  const leagueId=this.league.id;const newOwnerId=member.userId;
  if(!await this.confirmations.confirm({title:'Transfer league ownership?',message:`Make ${member.displayName} the owner of ${this.league.name}? They will gain full control, including managing members and deleting the league. You will remain a regular member and can leave afterwards. Only the new owner can transfer ownership back to you.`,confirmLabel:'Transfer ownership',tone:'danger'}))return;
  if(this.destroyed||this.busy||this.league?.id!==leagueId||!this.league.isOwner)return;
  this.busy=true;this.error='';this.message='';
  this.api.transferOwnership(leagueId,newOwnerId).pipe(finalize(this.finishWrite),takeUntilDestroyed(this.destroy)).subscribe({next:league=>{if(this.league?.id!==leagueId)return;this.league=league;this.issued=null;this.editing=false;this.members=null;this.message='Ownership transferred. You are now a regular member and can leave the league.';this.loadTab();},error:this.fail});
 }
 async removeMember(member:LeagueMember):Promise<void> {
  if(this.busy||!this.league?.isOwner||member.isOwner||!member.userId)return;
  const leagueId=this.league.id;const memberId=member.userId;
  if(!await this.confirmations.confirm({title:'Remove league member?',message:`Remove ${member.displayName} from this league and its table? Their account and global points stay saved. To prevent rejoining with the old invitation, generate a new access code.`,confirmLabel:'Remove member',tone:'danger'}))return;
  if(this.destroyed||this.busy||this.league?.id!==leagueId)return;
  this.busy=true;this.error='';this.message='';
  this.api.removeMember(leagueId,memberId).pipe(finalize(this.finishWrite),takeUntilDestroyed(this.destroy)).subscribe({next:()=>{if(this.league?.id!==leagueId)return;this.league={...this.league,memberCount:Math.max(1,this.league.memberCount-1)};this.board=null;this.message='Member removed from this league.';this.loadTab();},error:this.fail});
 }
 async rotate():Promise<void> {
  if(this.busy||!this.league?.isOwner)return;
  if(!await this.confirmations.confirm({title:'Generate a new access code?',message:'The previous code will stop working immediately. Existing members keep their access.',confirmLabel:'Generate new code'}))return;
  if(this.destroyed)return;this.busy=true;this.error='';this.api.rotate(this.league.id).pipe(finalize(this.finishWrite),takeUntilDestroyed(this.destroy)).subscribe({next:result=>{this.issued=result;this.message='New access code generated. Save it now and send it separately from the invitation link.';},error:this.fail});
 }
 async saveGames():Promise<void> {
  if(this.busy||!this.league?.isOwner||!this.selectedGames.length)return;
  if(!await this.confirmations.confirm({title:'Update league games?',message:'All periods of this league table will immediately use the new selection and existing Ranked scores. Global scores and other leagues do not change.',confirmLabel:'Update games'}))return;
  if(this.destroyed)return;this.busy=true;this.error='';this.api.updateGames(this.league.id,this.selectedGames).pipe(finalize(this.finishWrite),takeUntilDestroyed(this.destroy)).subscribe({next:league=>{this.league=league;this.editing=false;this.board=null;this.filterGame='all';this.boardPage=1;this.message='Games updated. The league table now uses this selection.';},error:this.fail});
 }
 async copy(value:string,label:string):Promise<void>{try{await navigator.clipboard.writeText(value);this.message=label+' copied.';}catch{this.message='Copy '+label.toLowerCase()+' manually from the field.';}this.detector.markForCheck();}
}
