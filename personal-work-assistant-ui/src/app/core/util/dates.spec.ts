import { addDays, dayDiff, dueLabel, parseIso, toIsoDate, todayIso } from './dates';

describe('date utils', () => {
  it('round-trips local dates without a UTC shift', () => {
    expect(toIsoDate(parseIso('2026-03-02'))).toBe('2026-03-02');
    expect(parseIso('2026-03-02').getDate()).toBe(2);
  });

  it('adds days across month boundaries', () => {
    expect(addDays('2026-01-31', 1)).toBe('2026-02-01');
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28');
  });

  it('computes day differences', () => {
    expect(dayDiff('2026-03-05', '2026-03-02')).toBe(3);
    expect(dayDiff('2026-03-02', '2026-03-05')).toBe(-3);
  });

  describe('dueLabel', () => {
    it('flags overdue, today and future dates', () => {
      const today = todayIso();
      expect(dueLabel(addDays(today, -2)).tone).toBe('overdue');
      expect(dueLabel(addDays(today, -2)).text).toBe('Overdue by 2 days');
      expect(dueLabel(addDays(today, -1)).text).toBe('Overdue by 1 day');
      expect(dueLabel(today)).toEqual({ text: 'Due today', tone: 'today' });
      expect(dueLabel(addDays(today, 1)).text).toBe('Due tomorrow');
      expect(dueLabel(addDays(today, 3)).text).toBe('Due in 3 days');
    });

    it('never shows completed tasks as overdue', () => {
      expect(dueLabel(addDays(todayIso(), -5), true).tone).toBe('normal');
    });

    it('handles missing due dates', () => {
      expect(dueLabel(null)).toEqual({ text: 'No due date', tone: 'none' });
    });
  });
});
