import { AfterViewInit, ChangeDetectionStrategy, Component, ElementRef, EventEmitter, Input, OnChanges, OnDestroy, Output, ViewChild } from '@angular/core';

@Component({
  selector: 'app-info-dialog', standalone: true, changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<dialog #dialog aria-modal="true" aria-labelledby="game-info-title" (cancel)="cancel($event)" (click)="backdrop($event)">
    <header><h2 id="game-info-title">{{ title }}</h2><button type="button" aria-label="Close dialog" (click)="close()">×</button></header>
    <div class="dialog-content"><ng-content></ng-content></div>
    <footer><button type="button" (click)="close()">Got it</button></footer>
  </dialog>`,
  styles: [`
    dialog{width:min(520px,calc(100vw - 28px));max-height:calc(100dvh - 32px);padding:24px;border:1px solid var(--border-strong);border-radius:18px;background:linear-gradient(145deg,var(--surface-raised),var(--surface));color:var(--text);box-shadow:0 28px 80px #0008;overflow:auto}
    dialog::backdrop{background:#020910c2;backdrop-filter:blur(5px)}header{display:flex;align-items:center;justify-content:space-between;gap:12px}h2{font-size:1.35rem;margin:0}button{min-height:44px;padding:10px 18px;border:1px solid var(--border-strong);border-radius:9px;background:transparent;color:var(--text);font:inherit;font-weight:800;cursor:pointer}header button{font-size:1.5rem;padding:4px 13px}button:hover{border-color:var(--accent)}.dialog-content{margin-top:18px}footer{display:flex;justify-content:flex-end;margin-top:20px}footer button{background:var(--accent);border-color:var(--accent);color:var(--on-accent)}
  `]
})
export class InfoDialogComponent implements AfterViewInit, OnChanges, OnDestroy {
  @Input() open = false;
  @Input() title = '';
  @Output() readonly closed = new EventEmitter<void>();
  @ViewChild('dialog', { static: true }) private dialog!: ElementRef<HTMLDialogElement>;
  private destroyed = false;
  private previouslyFocused?: HTMLElement;
  ngAfterViewInit(): void { this.sync(); }
  ngOnChanges(): void { queueMicrotask(() => this.sync()); }
  private sync(): void {
    if (this.destroyed || !this.dialog) return;
    const element = this.dialog.nativeElement;
    if (this.open && !element.open) {
      this.previouslyFocused = document.activeElement instanceof HTMLElement ? document.activeElement : undefined;
      element.showModal();
    } else if (!this.open && element.open) this.close();
  }
  close(): void {
    if (!this.dialog.nativeElement.open) return;
    this.dialog.nativeElement.close();
    if (this.previouslyFocused?.isConnected) this.previouslyFocused.focus({ preventScroll: true });
    this.previouslyFocused = undefined;
    this.closed.emit();
  }
  cancel(event: Event): void { event.preventDefault(); this.close(); }
  backdrop(event: MouseEvent): void {
    if (event.target !== this.dialog.nativeElement) return;
    const bounds = this.dialog.nativeElement.getBoundingClientRect();
    if (event.clientX < bounds.left || event.clientX > bounds.right || event.clientY < bounds.top || event.clientY > bounds.bottom) this.close();
  }
  ngOnDestroy(): void { this.destroyed = true; if (this.dialog?.nativeElement.open) this.dialog.nativeElement.close(); }
}
