export interface AnimationClock {
  now(): number;
  request(callback: FrameRequestCallback): number;
  cancel(id: number): void;
}
export interface NumberAnimation {
  from: number;
  to: number;
  duration?: number;
  reducedMotion?: boolean;
  onValue(value: number): void;
  onComplete?(): void;
  clock?: AnimationClock;
}
export const easeOutCubic = (t: number): number => 1 - Math.pow(1 - t, 3);

/** Presentation only: callers must supply the authoritative server result. */
export function animateNumber(options: NumberAnimation): () => void {
  const clock = options.clock ?? {
    now: () => performance.now(),
    request: (callback: FrameRequestCallback) => requestAnimationFrame(callback),
    cancel: (id: number) => cancelAnimationFrame(id)
  };
  const duration = options.duration ?? 1000;
  let cancelled = false;
  let frame: number | undefined;
  if (options.reducedMotion || duration <= 0) {
    options.onValue(options.to);
    options.onComplete?.();
    return () => { cancelled = true; };
  }
  const started = clock.now();
  options.onValue(options.from);
  const tick: FrameRequestCallback = timestamp => {
    if (cancelled) return;
    const progress = Math.max(0, Math.min(1, (timestamp - started) / duration));
    options.onValue(progress === 1 ? options.to : options.from + (options.to - options.from) * easeOutCubic(progress));
    if (progress === 1) options.onComplete?.();
    else frame = clock.request(tick);
  };
  frame = clock.request(tick);
  return () => { cancelled = true; if (frame !== undefined) clock.cancel(frame); };
}
