export type HigherLowerAction = 'higher' | 'lower' | 'next' | 'bank';
export type QuestionOutcome = 'correct' | 'incorrect' | 'unknown' | null;
export interface ShortcutAvailability { answer: boolean; next: boolean; bank: boolean; blocked: boolean; }
export interface ShortcutKey { key: string; repeat: boolean; ctrlKey: boolean; altKey: boolean; metaKey: boolean; }

export function higherLowerShortcut(event: ShortcutKey, available: ShortcutAvailability, editable: boolean, interactive: boolean): HigherLowerAction | 'help' | null {
  if (event.repeat || event.ctrlKey || event.altKey || event.metaKey || editable || available.blocked) return null;
  const key = event.key.toLowerCase();
  if (key === '?') return 'help';
  if (available.answer && (key === 'arrowup' || key === 'h')) return 'higher';
  if (available.answer && (key === 'arrowdown' || key === 'l')) return 'lower';
  // Enter on a focused control retains its native activation; never also continue globally.
  if (available.next && key === 'enter' && !interactive) return 'next';
  if (available.bank && key === 'b') return 'bank';
  return null;
}

export function restoreOutcomes(saved: unknown, answeredCount: number, latest?: { questionNumber: number; correct: boolean } | null): QuestionOutcome[] {
  const array = Array.isArray(saved) ? saved : [];
  const result: QuestionOutcome[] = Array.from({ length: 10 }, (_, index) => index < answeredCount
    ? array[index] === 'correct' || array[index] === 'incorrect' ? array[index] : 'unknown' : null);
  if (latest && latest.questionNumber >= 1 && latest.questionNumber <= Math.min(10, answeredCount)) {
    result[latest.questionNumber - 1] = latest.correct ? 'correct' : 'incorrect';
  }
  return result;
}
