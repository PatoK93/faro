import { Pipe, PipeTransform } from '@angular/core';

const LOCALE = 'es-AR';

/** Date and time in the time zone of the location (never the browser's). / Fecha y hora en la zona de la sede (nunca la del navegador). */
export function formatDateTime(iso: string, timeZone: string): string {
  return new Intl.DateTimeFormat(LOCALE, {
    timeZone,
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
    hour12: false,
  }).format(new Date(iso));
}

export function formatTime(iso: string, timeZone: string): string {
  return new Intl.DateTimeFormat(LOCALE, {
    timeZone,
    hour: '2-digit',
    minute: '2-digit',
    hour12: false,
  }).format(new Date(iso));
}

export function formatMoney(amount: number, currency: string): string {
  return new Intl.NumberFormat(LOCALE, {
    style: 'currency',
    currency: currency.toUpperCase(),
  }).format(amount);
}

@Pipe({ name: 'zoned' })
export class ZonedPipe implements PipeTransform {
  transform(iso: string, timeZone: string, part: 'datetime' | 'time' = 'datetime'): string {
    return part === 'time' ? formatTime(iso, timeZone) : formatDateTime(iso, timeZone);
  }
}

@Pipe({ name: 'money' })
export class MoneyPipe implements PipeTransform {
  transform(amount: number, currency: string): string {
    return formatMoney(amount, currency);
  }
}

/** Next Monday-to-Friday date as YYYY-MM-DD: the seeded location opens on weekdays. / Próximo día de lunes a viernes como YYYY-MM-DD: la sede de la semilla abre de lunes a viernes. */
export function nextBusinessDay(from: Date): string {
  const d = new Date(from);
  do {
    d.setDate(d.getDate() + 1);
  } while (d.getDay() === 0 || d.getDay() === 6);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}
