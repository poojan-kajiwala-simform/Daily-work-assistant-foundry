import { DateOnly, UtcTimestamp } from '../models/api.models';

const pad = (n: number) => String(n).padStart(2, '0');

/** Local calendar date as yyyy-MM-dd. */
export function toIsoDate(d: Date): DateOnly {
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
}

export const todayIso = (): DateOnly => toIsoDate(new Date());

/** Parses yyyy-MM-dd as a local date (avoids the UTC shift of `new Date('2026-03-02')`). */
export function parseIso(iso: DateOnly): Date {
  const [y, m, d] = iso.split('-').map(Number);
  return new Date(y, m - 1, d);
}

export function addDays(iso: DateOnly, n: number): DateOnly {
  const d = parseIso(iso);
  d.setDate(d.getDate() + n);
  return toIsoDate(d);
}

/** Monday of the week containing the date (weeks run Monday to Sunday, matching the API). */
export function mondayOf(iso: DateOnly): DateOnly {
  const d = parseIso(iso);
  return addDays(iso, -((d.getDay() + 6) % 7));
}

export function dayDiff(a: DateOnly, b: DateOnly): number {
  return Math.round((parseIso(a).getTime() - parseIso(b).getTime()) / 86_400_000);
}

export function formatDate(iso: DateOnly | null | undefined): string {
  if (!iso) return '—';
  const d = parseIso(iso);
  const sameYear = d.getFullYear() === new Date().getFullYear();
  return new Intl.DateTimeFormat(undefined, { weekday: 'short', day: 'numeric', month: 'short', ...(sameYear ? {} : { year: 'numeric' }) }).format(d);
}

export function formatDateTime(utc: UtcTimestamp | null | undefined): string {
  if (!utc) return '—';
  return new Intl.DateTimeFormat(undefined, { day: 'numeric', month: 'short', hour: 'numeric', minute: '2-digit' }).format(new Date(utc));
}

/** "Overdue by 3 days", "Due today", "Due tomorrow", "Due in 5 days". */
export function dueLabel(due: DateOnly | null, completed = false): { text: string; tone: 'overdue' | 'today' | 'normal' | 'none' } {
  if (!due) return { text: 'No due date', tone: 'none' };
  if (completed) return { text: formatDate(due), tone: 'normal' };
  const diff = dayDiff(due, todayIso());
  if (diff < 0) return { text: `Overdue by ${-diff} day${diff === -1 ? '' : 's'}`, tone: 'overdue' };
  if (diff === 0) return { text: 'Due today', tone: 'today' };
  if (diff === 1) return { text: 'Due tomorrow', tone: 'normal' };
  if (diff <= 7) return { text: `Due in ${diff} days`, tone: 'normal' };
  return { text: `Due ${formatDate(due)}`, tone: 'normal' };
}

export function greeting(now = new Date()): string {
  const h = now.getHours();
  return h < 12 ? 'Good morning' : h < 18 ? 'Good afternoon' : 'Good evening';
}
