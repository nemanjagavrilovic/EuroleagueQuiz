import { LeagueGameContextComponent } from './leagues/league-game-context.component';
import { ChangeDetectionStrategy, ChangeDetectorRef, Component, DestroyRef, ElementRef, HostListener, OnInit, ViewChild, inject } from '@angular/core';
import { NgIf, NgFor, DecimalPipe } from '@angular/common';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { finalize } from 'rxjs';
import { DataApiService, HigherLowerAttempt } from './data-api.service';
import { createGuestUuid } from './guest-identity';
import { AnalyticsService, QuizMode } from './analytics.service';
import { GuestGameInvitationComponent } from './shared/guest-game-invitation/guest-game-invitation.component';
import { GameLayoutService } from './shared/game-layout/game-layout.service';
import { InfoDialogComponent } from './shared/info-dialog/info-dialog.component';
import { animateNumber } from './shared/animation/animate-number';
import { HigherLowerAction, higherLowerShortcut, QuestionOutcome, restoreOutcomes } from './higher-lower-presentation';

type GameplayState = 'loading' | 'awaitingAnswer' | 'submittingAnswer' | 'revealingAnswer' | 'awaitingDecision' | 'completed' | 'error';
type Question = NonNullable<HigherLowerAttempt['question']>;

@Component({ selector: 'app-higher-lower', standalone: true, imports: [LeagueGameContextComponent, NgIf, NgFor, DecimalPipe, RouterLink, GuestGameInvitationComponent, InfoDialogComponent],
  templateUrl: './higher-lower.component.html', styleUrl: './higher-lower.component.css', changeDetection: ChangeDetectionStrategy.OnPush })
export class HigherLowerComponent implements OnInit {
  @ViewChild('gamePanel') private gamePanel?: ElementRef<HTMLElement>;
  private readonly api = inject(DataApiService);
  private readonly detector = inject(ChangeDetectorRef);
  private readonly analytics = inject(AnalyticsService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly route = inject(ActivatedRoute);
  private readonly layout = inject(GameLayoutService).acquire();
  private cancelValue?: () => void;
  private cancelPoints?: () => void;
  private revealDelay?: ReturnType<typeof setTimeout>;
  private needsRecovery = false;
  readonly mode: QuizMode = this.route.snapshot.queryParamMap.get('mode') === 'practice' ? 'practice'
    : this.route.snapshot.queryParamMap.get('mode') === 'ranked' ? 'ranked' : 'daily';
  readonly slots = Array.from({ length: 10 }, (_, index) => index);
  round: HigherLowerAttempt | null = null;
  question: Question | null = null;
  outcomes: QuestionOutcome[] = Array(10).fill(null);
  displayedValue = 0;
  displayedPoints = 0;
  busy = false;
  revealing = false;
  resultRevealed = false;
  feedbackVisible = false;
  decisionVisible = false;
  announcement = '';
  modal: 'instructions' | 'shortcuts' | null = null;
  error = '';

  constructor() { this.destroyRef.onDestroy(() => { this.cancelReveal(); this.layout.release(); }); }
  ngOnInit(): void { this.start(); }
  get state(): GameplayState {
    if (this.revealing) return 'revealingAnswer';
    if (this.busy) return this.round ? 'submittingAnswer' : 'loading';
    if (this.needsRecovery || this.error) return 'error';
    if (!this.round) return 'loading';
    if (this.round.completed) return 'completed';
    return this.round.answered ? 'awaitingDecision' : 'awaitingAnswer';
  }
  get completed(): boolean { return !!this.round?.completed && !this.revealing; }
  get canAnswer(): boolean { return this.state === 'awaitingAnswer'; }
  get canNext(): boolean { return this.state === 'awaitingDecision'; }
  get canBank(): boolean { return (this.canAnswer || this.canNext) && !!this.round && this.round.pointsAtRisk > 0; }
  get correct(): boolean { return this.resultRevealed && !!this.round?.lastResult?.correct; }
  get incorrect(): boolean { return this.resultRevealed && this.round?.lastResult?.correct === false; }
  get statistic(): string { return this.question?.statistic ?? this.round?.lastResult?.statistic ?? 'Daily result'; }
  get suffix(): string { return this.question?.unit ?? this.round?.lastResult?.unit ?? ''; }
  get numberFormat(): string { return /games (played|started)/i.test(this.statistic) ? '1.0-0' : '1.1-1'; }
  get target(): number { return this.question?.threshold ?? this.round?.lastResult?.threshold ?? 0; }
  get percentageWidth(): number { return Math.min(100, Math.max(0, this.displayedValue)); }
  get difference(): number { return Math.abs((this.round?.lastResult?.actualValue ?? this.target) - this.target); }
  get differenceUnit(): string { return this.suffix === '%' ? 'percentage points' : /per game/i.test(this.statistic) ? 'per game' : ''; }
  get direction(): string { return (this.round?.lastResult?.actualValue ?? 0) > this.target ? 'higher' : 'lower'; }

  start(): void {
    if (this.busy || this.revealing) return;
    this.cancelReveal(); this.busy = true; this.error = ''; this.layout.setActive(true);
    const saved = this.mode === 'practice' ? this.savedPractice() : null;
    this.api.startHigherLower(this.mode, saved).pipe(takeUntilDestroyed(this.destroyRef), finalize(() => { this.busy = false; this.detector.markForCheck(); })).subscribe({
      next: value => {
        this.needsRecovery = false; this.accept(value);
        if (!value.completed && value.questionNumber === 1 && !value.answered) this.analytics.quiz('start','higher-lower',this.mode);
      }, error: e => {
        this.needsRecovery = true; this.error = e.error?.message || 'The game could not be loaded. Please try again.';
        if (!this.round) this.layout.setActive(false);
      }
    });
  }
  private savedPractice(): string | null { try { return sessionStorage.getItem('higher-lower-practice'); } catch { return null; } }
  newPractice(): void {
    if (this.busy || this.revealing) return;
    this.cancelReveal(); try { sessionStorage.removeItem('higher-lower-practice'); } catch {}
    this.round = null; this.question = null; this.announcement = ''; this.outcomes = Array(10).fill(null); this.start();
  }
  act(action: HigherLowerAction): void {
    if (!this.round || this.modal || document.querySelector('dialog[open], [aria-modal="true"]:not(dialog)')) return;
    if ((action === 'higher' || action === 'lower') ? !this.canAnswer : action === 'next' ? !this.canNext : !this.canBank) return;
    const isAnswer = action === 'higher' || action === 'lower';
    const previousPoints = this.displayedPoints;
    const request = { challengeId: this.round.challengeId, commandId: createGuestUuid(), questionNumber: this.round.questionNumber, action };
    this.busy = true; this.error = ''; this.announcement = '';
    this.api.commandHigherLower(this.mode,this.round.sessionId,request).pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: value => {
        this.busy = false; this.accept(value, isAnswer, previousPoints);
        if (isAnswer) this.analytics.quiz('answer','higher-lower',this.mode,{ result: value.lastResult?.correct ? 'correct' : 'incorrect', round_number: value.questionNumber });
        if (value.completed) this.analytics.quiz('complete','higher-lower',this.mode,{score:value.score,reason:'answered'});
      }, error: () => {
        this.busy = false; this.needsRecovery = true; this.start();
      }
    });
  }
  private accept(value: HigherLowerAttempt, animate = false, previousPoints = 0): void {
    this.cancelReveal();
    this.round = value;
    if (this.mode === 'practice') { try { sessionStorage.setItem('higher-lower-practice',value.sessionId); } catch {} }
    this.restorePresentation(value);
    const hasCurrentResult = value.answered && value.lastResult?.questionNumber === value.questionNumber;
    this.resultRevealed = !animate && !!hasCurrentResult;
    this.feedbackVisible = this.resultRevealed;
    this.decisionVisible = !animate;
    this.displayedValue = hasCurrentResult && !animate ? value.lastResult!.actualValue : this.target;
    this.displayedPoints = animate ? previousPoints : value.completed ? value.score : value.pointsAtRisk;
    if (animate && hasCurrentResult) this.reveal(value.lastResult!.actualValue, previousPoints);
    else { this.layout.setActive(!value.completed); this.detector.markForCheck(); }
  }
  private restorePresentation(value: HigherLowerAttempt): void {
    const key = `higher-lower-presentation:${value.sessionId}`;
    let saved: { outcomes?: unknown; index?: number; question?: Question } = {};
    try { saved = JSON.parse(localStorage.getItem(key) ?? '{}') ?? {}; } catch {}
    const answeredCount = value.questionNumber - (value.answered ? 0 : 1);
    this.outcomes = restoreOutcomes(saved.outcomes, answeredCount, value.lastResult);
    this.question = value.question ?? (saved.index === value.questionNumber && typeof saved.question?.playerName === 'string'
      && typeof saved.question.threshold === 'number' ? saved.question : null);
    try { localStorage.setItem(key,JSON.stringify({ outcomes:this.outcomes,index:value.questionNumber,question:this.question })); } catch {}
  }
  private reveal(actual: number, previousPoints: number): void {
    this.revealing = true; this.layout.setActive(true);
    const reduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    const finish = () => {
      this.displayedPoints = this.round!.completed ? this.round!.score : this.round!.pointsAtRisk;
      this.revealing = false; this.layout.setActive(!this.round!.completed);
      const result = this.round!.lastResult!;
      this.announcement = `${result.correct ? 'Correct. Plus 10 points.' : 'Incorrect. Points reset.'} ${result.statistic}: ${result.actualValue}${result.unit}. Target: ${result.threshold}${result.unit}. ${this.round!.completed ? 'Run complete. Banked' : 'Points at risk'}: ${this.displayedPoints}.`;
      this.detector.markForCheck();
      const active = document.activeElement;
      if (active === document.body || (active instanceof HTMLButtonElement && active.disabled)) this.gamePanel?.nativeElement.focus({ preventScroll: true });
    };
    this.cancelValue = animateNumber({ from: this.target,to: actual,reducedMotion: reduced,onValue: value => { this.displayedValue = value; this.detector.markForCheck(); },onComplete: () => {
      this.resultRevealed = true; this.feedbackVisible = true; this.detector.markForCheck();
      const points = () => { this.decisionVisible = true; this.cancelPoints = animateNumber({ from: previousPoints,to: this.round!.completed ? this.round!.score : this.round!.pointsAtRisk,duration:150,reducedMotion:reduced,
        onValue: value => { this.displayedPoints=value; this.detector.markForCheck(); },onComplete:finish }); };
      if (reduced) points(); else this.revealDelay = setTimeout(points,150);
    } });
  }
  private cancelReveal(): void {
    this.cancelValue?.(); this.cancelPoints?.(); if (this.revealDelay !== undefined) clearTimeout(this.revealDelay);
    this.cancelValue = undefined; this.cancelPoints = undefined; this.revealDelay = undefined; this.revealing = false;
  }
  segmentStatus(index: number): QuestionOutcome | 'current' {
    if (this.round && index === this.round.questionNumber - 1 && (this.revealing || !this.round.answered && !this.round.completed)) return 'current';
    return this.outcomes[index];
  }
  segmentLabel(index: number): string {
    const status = this.segmentStatus(index);
    return `Question ${index + 1}: ${status === 'unknown' ? 'answered; result unavailable in this browser' : status ?? 'unanswered'}`;
  }
  openHelp(modal: 'instructions' | 'shortcuts'): void { if (!this.busy && !this.revealing) this.modal = modal; }
  @HostListener('document:keydown', ['$event'])
  keydown(event: KeyboardEvent): void {
    const target = event.target instanceof Element ? event.target : null;
    const editable = !!target?.closest('input,textarea,select,[contenteditable]:not([contenteditable="false"])');
    const interactive = !!target?.closest('button,a,summary,[role="button"]');
    const blocked = !!this.modal || !!document.querySelector('dialog[open], [aria-modal="true"]:not(dialog)') || this.busy || this.revealing;
    const action = higherLowerShortcut(event,{answer:this.canAnswer,next:this.canNext,bank:this.canBank,blocked},editable,interactive);
    if (!action) return;
    event.preventDefault();
    if (action === 'help') this.openHelp('shortcuts'); else this.act(action);
  }
}
