export interface DuelClockSnapshot {
  serverTimeUtc: string;
  deadlineUtc: string | null;
  remainingSeconds: number;
}

// Elapsed time is monotonic; changing the device clock cannot stall a turn.
// Only a fresh GET calibrates server time, never a replayed command receipt.
export class DuelCountdown {
  private serverAnchor = 0;
  private localAnchor = 0;
  private initialized = false;
  private deadline: number | null = null;
  private frozen = 0;

  accept(snapshot: DuelClockSnapshot, fresh: boolean, sentAt: number, receivedAt: number): void {
    if (fresh || !this.initialized) {
      this.serverAnchor = Date.parse(snapshot.serverTimeUtc) + Math.min(500, Math.max(0, receivedAt - sentAt) / 2);
      this.localAnchor = receivedAt;
      this.initialized = true;
    }
    this.deadline = snapshot.deadlineUtc ? Date.parse(snapshot.deadlineUtc) : null;
    this.frozen = snapshot.remainingSeconds;
  }

  seconds(now: number): number {
    const remaining = this.deadline === null ? this.frozen :
      (this.deadline - this.serverAnchor - Math.max(0, now - this.localAnchor)) / 1000;
    return Math.max(0, Math.min(30, Math.ceil(remaining)));
  }
}

export function retryableDuelError(status: number): boolean {
  return status === 0 || status === 408 || status === 429 || status >= 500;
}
