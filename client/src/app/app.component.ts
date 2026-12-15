import { ChangeDetectionStrategy, Component, ElementRef, HostListener, ViewChild, inject } from '@angular/core';
import { GameLayoutService } from './shared/game-layout/game-layout.service';
import { SeoService } from './seo.service';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { filter } from 'rxjs';
import { NgIf } from '@angular/common';
import { AuthService } from './auth.service';
import { ConfirmationModalComponent } from './shared/confirmation-modal/confirmation-modal.component';
import { CookieConsentComponent } from './shared/cookie-consent/cookie-consent.component';
import { CookieConsentService } from './shared/cookie-consent/cookie-consent.service';
import { AnalyticsService } from './analytics.service';
import { GridScoringNoticeComponent } from './shared/grid-scoring-notice/grid-scoring-notice.component';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [NgIf, RouterOutlet, RouterLink, RouterLinkActive, ConfirmationModalComponent, CookieConsentComponent, GridScoringNoticeComponent],
  templateUrl: './app.component.html',
  styleUrl: './app.component.css',
  changeDetection: ChangeDetectionStrategy.OnPush
})
export class AppComponent {
  @ViewChild('navigationHeader') private navigationHeader?: ElementRef<HTMLElement>;
  @ViewChild('menuToggle') private menuToggle?: ElementRef<HTMLButtonElement>;
  @ViewChild('accountMenu') private accountMenu?: ElementRef<HTMLElement>;
  private readonly seo = inject(SeoService);
  private readonly analytics = inject(AnalyticsService);
  readonly gameLayout = inject(GameLayoutService);
  readonly year = new Date().getFullYear();
  readonly auth = inject(AuthService);
  readonly cookieConsent = inject(CookieConsentService);
  mobileMenuOpen = false;
  profileMenuOpen = false;

  constructor() {
    inject(Router).events.pipe(filter(event => event instanceof NavigationEnd), takeUntilDestroyed()).subscribe(() => {
      this.closeMobileMenu(); this.closeProfileMenu();
    });
  }
  toggleMobileMenu(): void { this.mobileMenuOpen = !this.mobileMenuOpen; this.closeProfileMenu(); }
  closeMobileMenu(restoreFocus = false): void {
    const wasOpen = this.mobileMenuOpen;
    this.mobileMenuOpen = false;
    if (wasOpen && restoreFocus) this.menuToggle?.nativeElement.focus();
  }
  @HostListener('window:resize')
  closeMobileMenuOnDesktop(): void { if (window.innerWidth > 1050) this.closeMobileMenu(); }

  toggleProfileMenu(): void { this.closeMobileMenu(); this.profileMenuOpen = !this.profileMenuOpen; }
  closeProfileMenu(): void { this.profileMenuOpen = false; }

  logout(): void {
    this.closeProfileMenu();
    this.auth.logout();
  }

  @HostListener('document:click', ['$event'])
  closeProfileMenuFromOutside(event: MouseEvent): void {
    if (this.mobileMenuOpen && !this.navigationHeader?.nativeElement.contains(event.target as Node)) this.closeMobileMenu();
    if (this.profileMenuOpen && !this.accountMenu?.nativeElement.contains(event.target as Node)) this.closeProfileMenu();
  }

  @HostListener('document:keydown.escape')
  closeProfileMenuFromKeyboard(): void { this.closeProfileMenu(); this.closeMobileMenu(true); }
}
