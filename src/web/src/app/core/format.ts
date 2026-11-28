import { Pipe, PipeTransform } from '@angular/core';
import { Confidence } from './models';

const nf = new Map<number, Intl.NumberFormat>();

export function num(v: number | null | undefined, digits = 1): string {
  if (v === null || v === undefined || Number.isNaN(v)) return '—';
  let f = nf.get(digits);
  if (!f) {
    f = new Intl.NumberFormat('it-IT', { minimumFractionDigits: digits, maximumFractionDigits: digits });
    nf.set(digits, f);
  }
  return f.format(v);
}

export function eur(v: number | null | undefined, digits = 2): string {
  return v === null || v === undefined ? '—' : `€ ${num(v, digits)}`;
}

/** Data locale in formato yyyy-MM-dd. */
export function isoDate(d: Date): string {
  const p = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}`;
}

/** Data-ora locale in formato yyyy-MM-ddTHH:mm (per input datetime-local e API). */
export function isoDateTime(d: Date): string {
  const p = (n: number) => String(n).padStart(2, '0');
  return `${isoDate(d)}T${p(d.getHours())}:${p(d.getMinutes())}`;
}

export function parseDate(s: string): Date {
  const [y, m, d] = s.slice(0, 10).split('-').map(Number);
  if (s.length > 10) {
    const [hh, mm] = s.slice(11, 16).split(':').map(Number);
    return new Date(y, m - 1, d, hh, mm);
  }
  return new Date(y, m - 1, d);
}

export function dayLabel(s: string, opts: Intl.DateTimeFormatOptions = { weekday: 'short', day: 'numeric', month: 'short' }): string {
  return new Intl.DateTimeFormat('it-IT', opts).format(parseDate(s));
}

export function relativeDays(s: string, now = new Date()): string {
  const d = parseDate(s);
  const a = new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime();
  const b = new Date(now.getFullYear(), now.getMonth(), now.getDate()).getTime();
  const diff = Math.round((b - a) / 86400000);
  const time = new Intl.DateTimeFormat('it-IT', { hour: '2-digit', minute: '2-digit' }).format(d);
  if (diff === 0) return `oggi alle ${time}`;
  if (diff === 1) return `ieri alle ${time}`;
  return `${dayLabel(s, { day: 'numeric', month: 'long' })} alle ${time}`;
}

export const confidenceLabel: Record<Confidence, string> = {
  low: 'Affidabilità bassa',
  medium: 'Affidabilità media',
  high: 'Affidabilità alta',
};

@Pipe({ name: 'num' })
export class NumPipe implements PipeTransform {
  transform(v: number | null | undefined, digits = 1): string { return num(v, digits); }
}

@Pipe({ name: 'eur' })
export class EurPipe implements PipeTransform {
  transform(v: number | null | undefined, digits = 2): string { return eur(v, digits); }
}

@Pipe({ name: 'day' })
export class DayPipe implements PipeTransform {
  transform(v: string | null | undefined, style: 'short' | 'long' | 'weekday' | 'time' | 'datetime' = 'short'): string {
    if (!v) return '—';
    const opts: Record<string, Intl.DateTimeFormatOptions> = {
      short: { day: 'numeric', month: 'short' },
      long: { weekday: 'long', day: 'numeric', month: 'long' },
      weekday: { weekday: 'short' },
      time: { hour: '2-digit', minute: '2-digit' },
      datetime: { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' },
    };
    return dayLabel(v, opts[style]);
  }
}
