import { AdminCommunityReportComponent } from './admin-report/admin-community-report.component';
import { ChangeDetectionStrategy, Component, inject, OnDestroy, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { catchError, finalize, forkJoin, of, Subscription } from 'rxjs';
import { AdminAuditLog, AdminAuditLogPage, AdminAuditLogsService, GuestActivity, GuestsToday, DuelActivity } from './admin-audit-logs.service';

@Component({
  selector: 'app-admin-audit-logs',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterLink, AdminCommunityReportComponent],
  templateUrl: './admin-audit-logs.component.html',
  styleUrl: './admin-audit-logs.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AdminAuditLogsComponent implements OnDestroy {
  private readonly api = inject(AdminAuditLogsService);
  readonly result = signal<AdminAuditLogPage | null>(null);
  readonly loading = signal(false);
  readonly error = signal('');
  readonly guestActivity = signal<GuestActivity | null>(null);
  readonly activityError = signal('');
  readonly duelActivity = signal<DuelActivity | null>(null);
  readonly duelActivityError = signal('');
  readonly guestsToday = signal<GuestsToday | null>(null);
  readonly guestsTodayLoading = signal(false);
  readonly guestsTodayError = signal('');
  private todayRequest?: Subscription;
  private request?: Subscription;
  readonly actions = [
    ...['Created', 'JoinRequested', 'OpponentApproved', 'Ready', 'Answered', 'Surrendered', 'RematchRequested', 'RematchDeclined', 'RematchStarted', 'DrawOffered', 'DrawAccepted', 'DrawDeclined', 'Started', 'Paused', 'Resumed', 'TurnTimedOut', 'Finished'].map(action=>`Duel.${action}`),
    'League.Created', 'League.AdminDeleted', 'League.OwnershipTransferred', 'League.Renamed', 'League.Deleted', 'League.Joined', 'League.Left', 'League.AccessCodeRotated', 'League.GamesUpdated', 'League.MemberRemoved',
    'User.Registered', 'User.ProfileUpdated',
    'Auth.LoginSucceeded', 'Auth.LoginFailed', 'Auth.Logout', 'Auth.GoogleLoginSucceeded',
    'Auth.GoogleLoginFailed', 'Auth.SessionRefreshFailed',
    'Auth.EmailConfirmed', 'Auth.EmailConfirmationFailed', 'Auth.ConfirmationRequested', 'Auth.PasswordResetRequested',
    'Auth.PasswordSetupRequested', 'Auth.PasswordChanged',
    'Admin.UserSoftDeleted', 'Admin.TemporaryPasswordSent', 'Admin.ConfirmationResent',
    'Import.SeasonStarted', 'Import.SeasonCompleted', 'Import.SeasonFailed',
    'Import.AllSeasonsStarted', 'Import.AllSeasonsCompleted', 'Import.AllSeasonsFailed',
    'Contact.VerificationFailed', 'Contact.MessageSent', 'Contact.ValidationFailed', 'Contact.DeliveryFailed',
    ...['Grid', 'TeamHistory', 'MissingClub', 'CareerOrder', 'MysteryPlayer', 'StartingFive', 'HigherLower']
      .flatMap(game => ['Guest', 'Ranked', 'Practice', 'Daily']
        .flatMap(mode => [`Game.${game}${mode}Started`, `Game.${game}${mode}Completed`]))
  ];
  search = '';
  action = '';
  resultFilter = '';
  actorType = '';
  fromDate = '';
  toDate = '';
  page = 1;
  readonly pageSize = 25;

  constructor() { this.load(); }

  load(): void {
    this.loadGuestsToday();
    this.request?.unsubscribe();
    this.loading.set(true);
    this.error.set('');
    this.activityError.set('');
    this.duelActivityError.set('');
    this.duelActivity.set(null);
    this.result.set(null);
    this.guestActivity.set(null);
    const filters = {
      search: this.search.trim(),
      action: this.action,
      result: this.resultFilter,
      actorType: this.actorType,
      fromUtc: this.dateBoundary(this.fromDate, false),
      toUtc: this.dateBoundary(this.toDate, true)
    };
    this.request = forkJoin({
      page: this.api.getPage(filters, this.page, this.pageSize),
      duels: this.api.getDuelActivity(filters.fromUtc, filters.toUtc).pipe(catchError(() => {
        this.duelActivityError.set('Duel activity could not be loaded. Apply the filters to try again.');
        return of(null);
      })),
      activity: this.api.getGuestActivity(filters.fromUtc, filters.toUtc).pipe(catchError(() => {
        this.activityError.set('Guest activity could not be loaded. Apply the filters to try again.');
        return of(null);
      }))
    }).pipe(finalize(() => this.loading.set(false))).subscribe({
      next: ({ page, activity, duels }) => { this.result.set(page); this.page = page.page; this.guestActivity.set(activity); this.duelActivity.set(duels); },
      error: (error: HttpErrorResponse) => this.error.set(
        (error.error as { message?: string } | null)?.message || 'Audit logs could not be loaded.')
    });
  }

  loadGuestsToday(): void {
    this.todayRequest?.unsubscribe();
    this.guestsToday.set(null);
    this.guestsTodayLoading.set(true);
    this.guestsTodayError.set('');
    this.todayRequest = this.api.getGuestsToday().pipe(finalize(() => this.guestsTodayLoading.set(false))).subscribe({
      next: value => this.guestsToday.set(value),
      error: () => this.guestsTodayError.set("Today's guest count could not be loaded.")
    });
  }

  showDuelStarts(): void {
    this.action = 'Duel.Started'; this.search = ''; this.actorType = ''; this.resultFilter = '';
    this.applyFilters();
  }

  applyFilters(): void { this.page = 1; this.load(); }
  clearFilters(): void {
    this.search = ''; this.action = ''; this.resultFilter = ''; this.actorType = ''; this.fromDate = ''; this.toDate = '';
    this.page = 1; this.load();
  }
  previous(): void { if (this.page > 1) { this.page--; this.load(); } }
  next(): void { if (this.page < (this.result()?.totalPages ?? 1)) { this.page++; this.load(); } }
  ngOnDestroy(): void { this.request?.unsubscribe(); this.todayRequest?.unsubscribe(); }

  target(entry: AdminAuditLog): string {
    return entry.entityType ? `${entry.entityType}${entry.entityId ? ` · ${entry.entityId}` : ''}` : '—';
  }

  formattedDetails(entry: AdminAuditLog): string {
    const data: Record<string, unknown> = {};
    if (entry.detailsJson) {
      try { Object.assign(data, JSON.parse(entry.detailsJson) as Record<string, unknown>); }
      catch { data['details'] = 'Details could not be displayed.'; }
    }
    if (entry.correlationId) data['correlationId'] = entry.correlationId;
    if (entry.actorGuestId) data['guestId'] = entry.actorGuestId;
    return JSON.stringify(data, null, 2);
  }

  hasDetails(entry: AdminAuditLog): boolean { return !!entry.detailsJson || !!entry.correlationId; }

  private dateBoundary(value: string, endOfDay: boolean): string {
    if (!value) return '';
    const date = new Date(`${value}T${endOfDay ? '23:59:59.999' : '00:00:00'}`);
    return Number.isNaN(date.getTime()) ? '' : date.toISOString();
  }
}
