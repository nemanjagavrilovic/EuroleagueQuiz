import { Injectable, signal } from '@angular/core';
@Injectable({ providedIn: 'root' })
export class GameLayoutService {
  readonly footerHidden = signal(false);
  private owner?: object;
  acquire(): { setActive(active: boolean): void; release(): void } {
    const owner = {}; this.owner = owner; this.footerHidden.set(true);
    return {
      setActive: active => { if (this.owner === owner) this.footerHidden.set(active); },
      release: () => { if (this.owner === owner) { this.owner = undefined; this.footerHidden.set(false); } }
    };
  }
}
