import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Api } from '../core/api';
import { errorMessage } from '../core/auth';
import { DayPipe, NumPipe } from '../core/format';
import { DailyLog, Reading } from '../core/models';
import { Icon } from '../shared/icon';

@Component({
  selector: 'app-history',
  imports: [FormsModule, RouterLink, Icon, NumPipe, DayPipe],
  template: `
    <div class="page">
      <header class="page-header">
        <div>
          <h1>Storico</h1>
          <p class="subtitle">Letture del contatore e diario: puoi correggere o eliminare</p>
        </div>
        <div class="head-actions">
          <div class="segmented">
            <button type="button" [class.active]="tab() === 'readings'" (click)="tab.set('readings')">Letture</button>
            <button type="button" [class.active]="tab() === 'logs'" (click)="tab.set('logs')">Diario</button>
          </div>
          <a class="btn btn-sm btn-ghost mobile-only" routerLink="/impostazioni"><app-icon name="settings" [size]="16" /> Impostazioni</a>
        </div>
      </header>

      @if (error()) { <div class="alert error">{{ error() }}</div> }

      @if (tab() === 'readings') {
        <section class="card list">
          @for (r of readings(); track r.id) {
            @if (editing() === r.id) {
              <div class="row editing">
                <input class="input" type="datetime-local" [(ngModel)]="editAt" name="at" />
                <input class="input num" inputmode="decimal" [(ngModel)]="editValue" name="val" />
                <input class="input" placeholder="Nota" [(ngModel)]="editNote" name="note" />
                <div class="row-actions">
                  <button class="btn btn-sm btn-primary" type="button" (click)="saveReading(r)">Salva</button>
                  <button class="btn btn-sm btn-ghost" type="button" (click)="editing.set(null)">Annulla</button>
                </div>
              </div>
            } @else {
              <div class="row">
                <div class="main">
                  <div class="value num">{{ r.value | num: 3 }} <small>m³</small></div>
                  <div class="faint small">{{ r.readAt | day: 'datetime' }} @if (r.note) { · {{ r.note }} }</div>
                </div>
                <div class="delta num">
                  @if (r.delta !== null) {
                    <b>+{{ r.delta | num: 2 }} m³</b>
                    <div class="faint small">{{ r.perDay | num: 2 }} m³/g · {{ r.days | num: 1 }} g</div>
                  }
                </div>
                <div class="row-actions">
                  <button class="icon-btn" type="button" (click)="startEdit(r)" aria-label="Modifica"><app-icon name="edit" [size]="16" /></button>
                  <button class="icon-btn danger" type="button" (click)="deleteReading(r)" aria-label="Elimina"><app-icon name="trash" [size]="16" /></button>
                </div>
              </div>
            }
          } @empty {
            <div class="empty"><p>Nessuna lettura ancora.</p><a class="btn btn-accent" routerLink="/inserisci">Inserisci la prima</a></div>
          }
        </section>
      } @else {
        <section class="card list">
          @for (l of logs(); track l.date) {
            <div class="row">
              <div class="main">
                <div class="value">{{ l.date | day: 'long' }}</div>
                <div class="chips">
                  <span class="badge">{{ l.showers }} docce</span>
                  @if (l.fireplaceHours) { <span class="badge gas">camino {{ l.fireplaceHours | num: 1 }} h</span> }
                  @if (l.splitLivingHours) { <span class="badge info">split sala {{ l.splitLivingHours | num: 1 }} h</span> }
                  @if (l.splitStudyHours) { <span class="badge info">split studio {{ l.splitStudyHours | num: 1 }} h</span> }
                  @if (l.setpointDay || l.setpointNight) { <span class="badge warn">termostato {{ l.setpointDay ?? '–' }}° / {{ l.setpointNight ?? '–' }}°</span> }
                </div>
                @if (l.note) { <div class="faint small">{{ l.note }}</div> }
              </div>
              <div class="row-actions">
                <button class="icon-btn danger" type="button" (click)="deleteLog(l)" aria-label="Elimina"><app-icon name="trash" [size]="16" /></button>
              </div>
            </div>
          } @empty {
            <div class="empty"><p>Il diario è vuoto.</p></div>
          }
          <p class="faint small tip">Per modificare un giorno del diario apri "Inserisci", togli la spunta "Inserisci lettura" e scegli la data.</p>
        </section>
      }
    </div>
  `,
  styles: `
    .head-actions { display: flex; gap: 8px; align-items: center; flex-wrap: wrap; }
    @media (min-width: 960px) { .mobile-only { display: none; } }
    .list { padding: 4px 16px; }
    .row { display: flex; align-items: center; gap: 12px; padding: 14px 0; border-bottom: 1px solid var(--border); }
    .row:last-of-type { border-bottom: 0; }
    .main { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 4px; }
    .value { font-weight: 600; small { color: var(--text-3); font-weight: 500; } }
    .delta { text-align: right; color: var(--gas); }
    .chips { display: flex; gap: 6px; flex-wrap: wrap; }
    .row-actions { display: flex; gap: 6px; }
    .icon-btn {
      appearance: none; width: 34px; height: 34px; border-radius: 10px; border: 1px solid var(--border); background: var(--surface);
      color: var(--text-2); display: grid; place-items: center; cursor: pointer;
      &:hover { background: var(--surface-2); }
      &.danger:hover { color: var(--bad); }
    }
    .editing { display: grid; grid-template-columns: 1fr; gap: 8px; }
    @media (min-width: 720px) { .editing { grid-template-columns: 1.2fr 1fr 1.4fr auto; } }
    .tip { padding: 12px 0; }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class HistoryPage {
  private readonly api = inject(Api);
  readonly tab = signal<'readings' | 'logs'>('readings');
  readonly readings = signal<Reading[]>([]);
  readonly logs = signal<DailyLog[]>([]);
  readonly editing = signal<number | null>(null);
  readonly error = signal('');
  editAt = '';
  editValue = '';
  editNote = '';

  constructor() { this.load(); }

  private load(): void {
    this.api.readings().subscribe({ next: r => this.readings.set(r), error: e => this.error.set(errorMessage(e)) });
    this.api.logs().subscribe({ next: l => this.logs.set(l), error: e => this.error.set(errorMessage(e)) });
  }

  startEdit(r: Reading): void {
    this.editAt = r.readAt.slice(0, 16);
    this.editValue = String(r.value).replace('.', ',');
    this.editNote = r.note ?? '';
    this.editing.set(r.id);
  }

  saveReading(r: Reading): void {
    const value = Number(this.editValue.replace(',', '.'));
    if (!Number.isFinite(value)) { this.error.set('Valore non valido.'); return; }
    this.error.set('');
    this.api.updateReading(r.id, this.editAt, value, this.editNote || null).subscribe({
      next: () => { this.editing.set(null); this.load(); },
      error: e => this.error.set(errorMessage(e)),
    });
  }

  deleteReading(r: Reading): void {
    if (!confirm(`Eliminare la lettura di ${r.value} m³? L'operazione non si può annullare.`)) return;
    this.api.deleteReading(r.id).subscribe({ next: () => this.load(), error: e => this.error.set(errorMessage(e)) });
  }

  deleteLog(l: DailyLog): void {
    if (!confirm('Eliminare il diario di questo giorno? L\'operazione non si può annullare.')) return;
    this.api.deleteLog(l.date).subscribe({ next: () => this.load(), error: e => this.error.set(errorMessage(e)) });
  }
}
