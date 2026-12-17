import { DomSanitizer } from '@angular/platform-browser';
import { CommonModule } from '@angular/common';
import { ChangeDetectionStrategy, ChangeDetectorRef, Component, NgZone, OnDestroy, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { HttpErrorResponse } from '@angular/common/http';
import { Subscription } from 'rxjs';
import * as QRCode from 'qrcode';
import { AuthService } from '../auth.service';
import { DataApiService, Player, Team } from '../data-api.service';
import { BasketballLoaderComponent } from '../basketball-loader.component';
import { ConfirmationModalService } from '../shared/confirmation-modal/confirmation-modal.service';
import { DuelHistory, DuelPerson, DuelService, DuelView } from './duel.service';
import { DuelCountdown, retryableDuelError } from './duel-presentation';

@Component({
  selector: 'app-duel', standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, BasketballLoaderComponent],
  templateUrl: './duel.component.html', styleUrl: './duel.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class DuelComponent implements OnInit, OnDestroy {
  readonly auth = inject(AuthService);
  private readonly api = inject(DuelService);
  private readonly playersApi = inject(DataApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmationModalService);
  private readonly sanitizer = inject(DomSanitizer);
  private readonly detector = inject(ChangeDetectorRef);
  private readonly zone = inject(NgZone);
  private readonly countdown = new DuelCountdown();

  room: DuelView | null = null;
  readonly levels = ['Easy', 'Normal', 'Hard', 'Legend'];
  readonly columns = [0, 1, 2];
  level = 'Normal'; busy = false; initialLoading = false; loadFailed = false;
  error = ''; message = ''; connected = false; historyError = '';
  search = ''; suggestions: Player[] = []; active = -1; selectedCell = -1; searchLoading = false;
  invite = ''; qr = ''; joinLink = ''; history: DuelHistory[] = []; page = 1; historyTotal = 0; historyLoading = false;
  get historyPages(): number { return Math.max(1, Math.ceil(this.historyTotal / 10)); }
  copyStatus = ''; copied = false; action = ''; id = '';
  private createId = crypto.randomUUID();
  private pending: Record<string, unknown> | null = null;
  private retryNeeded = false;
  private disposed = false;
  private stop?: () => void;
  private poll?: ReturnType<typeof setInterval>;
  private clock?: ReturnType<typeof setInterval>;
  private debounce?: ReturnType<typeof setTimeout>;
  private copyTimer?: ReturnType<typeof setTimeout>;
  private request?: Subscription;
  private searchRevision = 0; private reading = false; private again = false;
  private rematchSeen: string | null = null; private rematchPrompt: string | null = null;
  private drawSeen: string | null = null; private drawPrompt: string | null = null;
  private deadlineRefresh = '';
  now = performance.now();
  private readonly viewport = () => document.documentElement.style.setProperty('--duel-keyboard',
    Math.max(0, innerHeight - (visualViewport?.height ?? innerHeight) - (visualViewport?.offsetTop ?? 0)) + 'px');

  get me() { return this.auth.user()?.id; }
  get selectedPair(): string {
    const grid=this.room?.grid;
    return grid&&this.selectedCell>=0 ? grid.rowTeams[Math.floor(this.selectedCell/3)].name+' × '+grid.columnTeams[this.selectedCell%3].name : '';
  }
  setLevel(level:string): void {if(this.level!==level){this.level=level;this.createId=crypto.randomUUID();}}
  get self() { return this.room?.players.find(p => p.id === this.me); }
  get opponent() { return this.room?.players.find(p => p.id !== this.me); }
  get mine() { return this.connected && this.room?.phase === 'Playing' && this.room.turnUserId === this.me && this.seconds > 0; }
  get member() { return this.room?.players.some(p => p.id === this.me) ?? false; }
  get terminal() { return !!this.room && ['Finished', 'Interrupted', 'Expired'].includes(this.room.phase); }
  get seconds() { return this.countdown.seconds(this.now); }
  get canRetry() { return this.retryNeeded && !!this.pending && !this.busy; }
  get showConnectionRetry() { return !!this.id && !this.room && this.loadFailed && !this.initialLoading && !this.busy && !this.canRetry; }
  get showLoader() { return this.initialLoading || this.busy && ['create', 'ready', 'rematch', 'join'].includes(this.action); }
  get loadingMessage() {
    if (this.action === 'create') return 'Creating your duel…';
    if (this.action === 'ready' || this.action === 'rematch') return 'Preparing the court…';
    return 'Opening your duel…';
  }
  get nativeLink() {
    const token = sessionStorage.getItem('duel-invite-' + this.id);
    return this.sanitizer.bypassSecurityTrustUrl('pickandroll://duels/' + this.id + (token ? '#token=' + encodeURIComponent(token) : ''));
  }
  get outcome() {
    const r = this.room;
    if (!r) return '';
    if (r.phase === 'Expired') return 'Invitation expired';
    if (r.phase === 'Interrupted') return 'Match interrupted — no win or loss';
    if (r.outcome === 'Draw') return 'Draw';
    return r.winnerId === this.me ? 'You won!' : 'Your opponent won';
  }

  ngOnInit(): void {
    visualViewport?.addEventListener('resize', this.viewport);
    visualViewport?.addEventListener('scroll', this.viewport);
    this.viewport();
    this.id = this.route.snapshot.paramMap.get('id') ?? '';
    this.clock = setInterval(() => {
      const previous = this.seconds;
      this.now = performance.now();
      if (previous !== this.seconds) this.update();
      const r = this.room;
      const key = `${r?.matchId}:${r?.turn}:${r?.phase}`;
      if (r && ['Playing', 'Countdown'].includes(r.phase) && this.seconds === 0 && key !== this.deadlineRefresh) {
        this.deadlineRefresh = key;
        void this.refresh();
      }
    }, 200);
    if (!this.id) { void this.loadHistory(); return; }
    this.initialLoading = true;
    this.poll = setInterval(() => void this.refresh(), 5000);
    const token = new URLSearchParams(this.route.snapshot.fragment ?? '').get('token') ?? this.route.snapshot.queryParamMap.get('token');
    if (token) {
      sessionStorage.setItem('duel-invite-' + this.id, token);
      void this.send('join', { inviteToken: token });
    } else void this.refresh();
  }

  ngOnDestroy(): void {
    this.disposed = true;
    if (this.rematchPrompt || this.drawPrompt) this.confirm.cancel();
    this.stop?.(); clearInterval(this.poll); clearInterval(this.clock);
    clearTimeout(this.debounce); clearTimeout(this.copyTimer); this.request?.unsubscribe();
    visualViewport?.removeEventListener('resize', this.viewport);
    visualViewport?.removeEventListener('scroll', this.viewport);
    document.documentElement.style.removeProperty('--duel-keyboard');
  }

  // The root layout is OnPush. Async HTTP, clipboard, WebSocket and timer
  // changes must dirty this view and its ancestors, including on reconnect.
  private update(): void {
    if (!this.disposed) this.zone.run(() => this.detector.markForCheck());
  }

  async create(): Promise<void> {
    if (this.busy) return;
    this.busy = true; this.action = 'create'; this.error = ''; this.update();
    try {
      const r = await this.api.create(this.level, this.createId);
      if (this.disposed) return;
      if (r.inviteToken) sessionStorage.setItem('duel-invite-' + r.id, r.inviteToken);
      await this.router.navigate(['/duels', r.id]);
    } catch (e) { this.fail(e); }
    finally { this.busy = false; this.action = ''; this.update(); }
  }

  async openInvite(): Promise<void> {
    try {
      const u = new URL(this.joinLink);
      if (!['pickandroll.io', 'www.pickandroll.io', location.hostname].includes(u.hostname) ||
          !/^\/duels\/[0-9a-f-]{36}$/i.test(u.pathname)) throw new Error();
      await this.router.navigateByUrl(u.pathname + u.search + u.hash);
    } catch { this.error = 'Paste a valid Pick & Roll duel invitation.'; this.update(); }
  }

  async loadHistory(): Promise<void> {
    if (this.historyLoading) return;
    this.historyLoading = true; this.historyError = ''; this.update();
    try {
      const result = await this.api.history(this.page);
      if (this.disposed) return;
      this.history = result.items; this.page = result.page; this.historyTotal = result.totalCount;
    }
    catch { this.historyError = 'Duel history could not be loaded.'; }
    finally { this.historyLoading = false; this.update(); }
  }
  async historyPage(delta: number): Promise<void> {
    if (this.historyLoading) return;
    const previous = this.page; this.page = Math.min(this.historyPages, Math.max(1, this.page + delta));
    await this.loadHistory(); if (this.historyError) this.page = previous;
  }

  private startLive(): void {
    if (this.stop || this.disposed) return;
    this.stop = this.api.connect(this.id, () => void this.refresh(), value => {
      this.connected = value; this.checkDraw(); this.update();
    });
  }

  async reconnect(): Promise<void> {
    this.initialLoading = true; this.loadFailed = false; this.error = ''; this.update();
    await this.refresh();
  }

  async refresh(): Promise<void> {
    if (this.disposed || !this.id) return;
    if (this.reading) { this.again = true; return; }
    this.reading = true;
    const sentAt = performance.now();
    try {
      const r = await this.api.get(this.id);
      if (this.disposed) return;
      this.accept(r, true, sentAt);
      this.loadFailed = false;
      if (!this.retryNeeded) this.error = '';
      this.startLive();
    } catch (e) {
      if (!this.busy) { this.loadFailed = true; this.fail(e); }
    } finally {
      this.reading = false; this.initialLoading = false; this.update();
      if (this.again && !this.disposed) { this.again = false; void this.refresh(); }
    }
  }

  private accept(r: DuelView, freshClock = false, sentAt = performance.now()): void {
    if (this.disposed || this.room && r.revision < this.room.revision) return;
    const old = this.room;
    this.room = r; this.now = performance.now();
    this.countdown.accept(r, freshClock, sentAt, this.now);
    if (r.message) this.message = r.message;
    else if (old?.turn !== r.turn || old?.matchId !== r.matchId || old?.phase !== r.phase || old?.drawOfferId !== r.drawOfferId) this.message = '';
    if (old?.turn !== r.turn || old?.matchId !== r.matchId || r.phase !== 'Playing') {
      this.selectedCell = -1; this.clearSearch();
    }
    if (this.pending && this.acknowledgedBy(r, this.pending)) {
      this.pending = null; this.retryNeeded = false; this.error = '';
    }
    const token = sessionStorage.getItem('duel-invite-' + r.id);
    if (token && r.hostId === this.me && !r.opponentId && !this.terminal) {
      const link = new URL('/duels/' + r.id, location.origin).href + '#token=' + encodeURIComponent(token);
      if (this.invite !== link || !this.qr) {
        this.invite = link;
        void QRCode.toDataURL(link, { width: 200, margin: 2 }).then(value => {
          if (!this.disposed && this.invite === link) { this.qr = value; this.update(); }
        });
      }
    } else { this.invite = ''; this.qr = ''; }
    this.checkDraw(); this.checkRematch();
    this.update();
  }

  private acknowledgedBy(r: DuelView, pending: Record<string, unknown>): boolean {
    const me = r.players.find(p => p.id === this.me);
    switch (pending['action']) {
      case 'join': return true; // A successful authorized GET proves membership/request persistence.
      case 'answer': return r.matchId !== pending['matchId'] || r.turn > Number(pending['turn']) || this.terminal;
      case 'ready': return !!me?.ready || r.phase !== 'Lobby';
      case 'rematch': return !!me?.rematch || r.matchId !== pending['matchId'] || !this.terminal;
      case 'offer-draw': return r.matchId !== pending['matchId'] || r.lastDrawOfferId === pending['commandId'];
      case 'accept-draw': return this.terminal || r.matchId !== pending['matchId'];
      case 'decline-draw': return r.matchId !== pending['matchId'] || r.drawOfferId !== pending['drawOfferId'];
      case 'surrender': return this.terminal || r.matchId !== pending['matchId'];
      case 'approve': return r.opponentId === pending['candidateId'];
      default: return false;
    }
  }

  async send(action: string, extra: Record<string, unknown> = {}): Promise<void> {
    if (this.busy || this.disposed) return;
    this.pending = { commandId: crypto.randomUUID(), action, matchId: this.room?.matchId, ...extra };
    await this.executePending();
  }

  async retry(): Promise<void> { if (this.canRetry) await this.executePending(); }

  private async executePending(): Promise<void> {
    const command = this.pending;
    if (!command || this.busy) return;
    this.busy = true; this.action = String(command['action']); this.retryNeeded = false;
    this.error = ''; this.update();
    try {
      const r = await this.api.command(this.id, command);
      this.accept(r); this.pending = null; this.retryNeeded = false;
      this.startLive();
      void this.refresh();
    } catch (e) {
      // A revision from SignalR may have already confirmed this command while
      // its HTTP response was lost. Do not revive a stale retry button.
      if (this.pending === command) {
        this.retryNeeded = e instanceof HttpErrorResponse && retryableDuelError(e.status);
        if (!this.retryNeeded) this.pending = null;
        this.fail(e);
      }
    } finally {
      this.busy = false; this.action = ''; this.initialLoading = false; this.checkDraw(); this.checkRematch(); this.update();
    }
  }

  reviewDraw(): void { this.drawSeen = null; this.checkDraw(); }
  private checkDraw(): void {
    const r = this.room;
    const key = r?.matchId && r.drawOfferId ? `${r.matchId}:${r.drawOfferId}` : null;
    const incoming = !!key && r?.phase === 'Playing' && this.connected && this.member && r.drawOfferedBy !== this.me;
    if (!incoming || this.drawPrompt && this.drawPrompt !== key) {
      this.drawSeen = null;
      if (this.drawPrompt) { this.drawPrompt = null; this.confirm.cancel(); }
      if (!incoming) return;
    }
    if (this.busy || this.drawSeen === key || this.drawPrompt === key) return;
    if (this.rematchPrompt) { this.rematchPrompt = null; this.confirm.cancel(); }
    this.drawSeen = key; this.drawPrompt = key;
    const matchId = r!.matchId, offerId = r!.drawOfferId;
    void this.confirm.confirm({
      title: 'Draw offer',
      message: `${this.opponent?.name ?? 'Your opponent'} offers a draw. Accept to end this match without a winner. The turn timer keeps running.`,
      confirmLabel: 'Accept draw', cancelLabel: 'Decline'
    }).then(async accepted => {
      if (this.disposed || this.drawPrompt !== key) return;
      this.drawPrompt = null;
      if (this.room?.matchId !== matchId || this.room?.drawOfferId !== offerId || this.room?.phase !== 'Playing' || !this.connected) return;
      await this.respondToDraw(accepted);
    });
  }

  private checkRematch(): void {
    const r = this.room;
    const incoming = !!r?.matchId && this.terminal && !!this.opponent?.rematch && !this.self?.rematch;
    if (!incoming) {
      this.rematchSeen = null;
      if (this.rematchPrompt) { this.rematchPrompt = null; this.confirm.cancel(); }
      return;
    }
    if(this.busy)return;
    const key = `${r!.matchId}:${this.opponent!.id}`;
    if (this.rematchSeen === key) return;
    this.rematchSeen = key; this.rematchPrompt = key;
    const matchId = r!.matchId;
    void this.confirm.confirm({
      title: 'Rematch request', message: `${this.opponent!.name} wants a rematch. New board, same ${r!.difficulty} level, swapped X/O signs.`,
      confirmLabel: 'Accept rematch', cancelLabel: 'Not now'
    }).then(async accepted => {
      if (this.disposed || this.rematchPrompt !== key) return;
      this.rematchPrompt = null;
      if (this.room?.matchId !== matchId || !this.terminal) return;
      await this.send(accepted ? 'rematch' : 'decline-rematch');
    });
  }

  choose(index: number): void {
    if (this.mine && !this.busy && !this.room?.cells[index].sign) {
      this.selectedCell = index; this.message = ''; this.clearSearch();
    }
  }
  searchChanged(): void {
    clearTimeout(this.debounce); this.request?.unsubscribe(); this.suggestions = []; this.active = -1; this.searchLoading = false;
    const revision = ++this.searchRevision; const term = this.search.trim();
    if (term.length < 2 || !this.mine || this.selectedCell < 0) return;
    const cell = this.selectedCell, matchId = this.room?.matchId, turn = this.room?.turn;
    // Cancellation saves work; the revision/context guard also protects errors,
    // loading state and responses that race with a new input, cell or turn.
    const current = () => !this.disposed && revision === this.searchRevision && this.mine &&
      this.selectedCell === cell && this.room?.matchId === matchId && this.room?.turn === turn;
    this.debounce = setTimeout(() => {
      if (!current()) return;
      this.searchLoading = true; this.update();
      this.request = this.playersApi.searchPlayers(term).subscribe({
        next: players => { if (current()) { this.suggestions = players; this.searchLoading = false; this.update(); } },
        error: () => { if (current()) { this.suggestions = []; this.searchLoading = false; this.update(); } }
      });
    }, 250);
  }
  key(event: KeyboardEvent): void {
    if (!this.suggestions.length) return;
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault(); this.active = (this.active + (event.key === 'ArrowDown' ? 1 : -1) + this.suggestions.length) % this.suggestions.length;
      document.getElementById('duel-option-' + this.active)?.scrollIntoView({ block: 'nearest' });
    }
    if (event.key === 'Enter' && this.active >= 0) { event.preventDefault(); void this.answer(this.suggestions[this.active]); }
    if (event.key === 'Escape') this.suggestions = [];
  }
  async answer(player: Player): Promise<void> {
    if (!this.mine || this.selectedCell < 0 || this.busy) return;
    const cell = this.selectedCell; const turn = this.room!.turn;
    this.clearSearch(); await this.send('answer', { turn, cell, playerId: player.id });
  }
  private clearSearch(): void {
    this.search = ''; this.suggestions = []; this.active = -1; this.searchLoading = false; ++this.searchRevision;
    clearTimeout(this.debounce); this.request?.unsubscribe();
  }
  async respondToDraw(accept: boolean): Promise<void> {
    if (!this.connected || this.room?.phase !== 'Playing' || !this.room.drawOfferId || this.room.drawOfferedBy === this.me) return;
    await this.send(accept ? 'accept-draw' : 'decline-draw', { drawOfferId: this.room.drawOfferId });
  }
  async surrender(): Promise<void> {
    if (await this.confirm.confirm({ title: 'Surrender this duel?', message: 'Your opponent wins this match. Your daily points are unaffected.', confirmLabel: 'Surrender', tone: 'danger' }))
      await this.send('surrender');
  }

  async copy(): Promise<void> {
    try {
      await navigator.clipboard.writeText(this.invite);
      this.copied = true; this.copyStatus = 'Invitation copied to clipboard.';
    } catch {
      this.copied = false; this.copyStatus = 'Select the invitation link and copy it manually.';
    }
    this.update(); clearTimeout(this.copyTimer);
    this.copyTimer = setTimeout(() => { this.copied = false; this.update(); }, 3000);
  }
  teamTitle(team: Team): string { return team.shortName || team.name; }
  trackPerson(_index: number, person: DuelPerson): string { return person.id; }
  private fail(e: unknown): void {
    this.error = e instanceof HttpErrorResponse ? (e.error?.message ?? 'Cannot connect to the duel. Please retry.') : 'Cannot connect to the duel. Please retry.';
    this.update();
  }
}
