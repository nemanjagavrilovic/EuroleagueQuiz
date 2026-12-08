import { DOCUMENT } from '@angular/common';
import { afterNextRender, DestroyRef, Directive, ElementRef, NgZone, inject } from '@angular/core';

/** Keeps fixed controls inside the visible viewport when a mobile keyboard overlays the page. */
@Directive({ selector: '[appVisualViewport]', standalone: true })
export class VisualViewportDirective {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly document = inject(DOCUMENT);
  private readonly zone = inject(NgZone);
  private readonly destroyRef = inject(DestroyRef);

  constructor() {
    afterNextRender(() => {
      const window = this.document.defaultView;
      if (!window) return;
      const viewport = window.visualViewport;
      let frame = 0;
      const update = () => {
        frame = 0;
        const height = viewport?.height ?? window.innerHeight;
        const bottom = (viewport?.offsetTop ?? 0) + height;
        // Some browsers resize the layout viewport; others only shrink/pan the visual viewport.
        const inset = Math.max(0, window.innerHeight - bottom);
        this.host.style.setProperty('--keyboard-inset', `${inset}px`);
        this.host.style.setProperty('--visible-viewport-height', `${height}px`);
      };
      const schedule = () => {
        if (!frame) frame = window.requestAnimationFrame(update);
      };
      this.zone.runOutsideAngular(() => {
        update();
        viewport?.addEventListener('resize', schedule, { passive: true });
        viewport?.addEventListener('scroll', schedule, { passive: true });
        window.addEventListener('resize', schedule, { passive: true });
        this.host.addEventListener('focusin', schedule);
        this.host.addEventListener('focusout', schedule);
      });
      this.destroyRef.onDestroy(() => {
        if (frame) window.cancelAnimationFrame(frame);
        viewport?.removeEventListener('resize', schedule);
        viewport?.removeEventListener('scroll', schedule);
        window.removeEventListener('resize', schedule);
        this.host.removeEventListener('focusin', schedule);
        this.host.removeEventListener('focusout', schedule);
        this.host.style.removeProperty('--keyboard-inset');
        this.host.style.removeProperty('--visible-viewport-height');
      });
    });
  }
}
