import { formatDateTime, formatMoney, formatTime, nextBusinessDay } from './format';

describe('format helpers', () => {
  it('shows a time in the zone of the location, not the browser zone', () => {
    // 12:00 UTC is 09:00 in Buenos Aires (UTC-3, no DST).
    expect(formatTime('2026-12-07T12:00:00Z', 'America/Argentina/Buenos_Aires')).toBe('09:00');
    expect(formatDateTime('2026-12-07T12:00:00Z', 'America/Argentina/Buenos_Aires')).toContain(
      '09:00',
    );
  });

  it('formats money with the currency of the tenant', () => {
    expect(formatMoney(5000, 'Ars')).toContain('5.000');
    expect(formatMoney(5000, 'Usd')).toContain('US$');
  });

  it('skips the weekend when looking for the next business day', () => {
    expect(nextBusinessDay(new Date(2026, 11, 4))).toBe('2026-12-07'); // Friday -> Monday
    expect(nextBusinessDay(new Date(2026, 11, 7))).toBe('2026-12-08'); // Monday -> Tuesday
  });
});
