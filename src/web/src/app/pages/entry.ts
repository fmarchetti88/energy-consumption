import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Api } from '../core/api';
import { errorMessage } from '../core/auth';
import { DayPipe, EurPipe, NumPipe, isoDate, isoDateTime, relativeDays } from '../core/format';
import { EntryResponse, Reading } from '../core/models';
import { Icon } from '../shared/icon';
import { Stepper } from '../shared/stepper';

@Component({
  selector: 'app-entry',
  imports: [FormsModule, RouterLink, Icon, Stepper, NumPipe, EurPipe, DayPipe],
  template: `
    <div class="page narrow">
      <header class="page-header">
        <div>
          <h1>Inserisci</h1>
          <p class="subtitle">Lettura del contatore e diario della giornata</p>
        </div>
      </header>

      @if (result(); as r) {
        <section class="card done">
          <span class="check"><app-icon name="check" [size]="26" /></span>
          <h2>Salvato!</h2>
          @if (r.interval; as i) {
            <p class="muted">Dalla lettura precedente ({{ i.from | day: 'datetime' }})</p>
            <div class="result-grid">
              <div><div class="card-caption">Consumo</div><div class="rv num">{{ i.gas | num: 2 }} m³</div></div>
              <div><div class="card-caption">Al giorno</div><div class="rv num">{{ i.perDay | num: 2 }} m³</div></div>
              <div><div class="card-caption">Costo</div><div class="rv num">{{ i.cost | eur }}</div></div>
            </div>
            @if (i.deltaVsExpectedPct !== null) {
              <p class="verdict" [class.good]="i.deltaVsExpectedPct <= 0" [class.bad]="i.deltaVsExpectedPct > 5">
                @if (i.deltaVsExpectedPct > 5) {
                  Hai consumato il {{ i.deltaVsExpectedPct | num: 0 }}% in più di quanto previsto per queste temperature.
                } @else if (i.deltaVsExpectedPct < -5) {
                  Ottimo: il {{ -i.deltaVsExpectedPct | num: 0 }}% in meno di quanto previsto per queste temperature.
                } @else {
                  In linea con quanto previsto per queste temperature.
                }
              </p>
            }
            @if (i.days > 1.5) {
              <p class="small muted">Sono passati {{ i.days | num: 1 }} giorni: il consumo è stato ripartito sui giorni in base alla temperatura.</p>
            }
          } @else if (r.reading) {
            <p class="muted">È la prima lettura: dalla prossima vedrai il consumo.</p>
          } @else {
            <p class="muted">Diario del {{ r.log.date | day: 'long' }} aggiornato.</p>
          }
          <div class="actions">
            <a class="btn btn-primary" routerLink="/">Vai alla dashboard</a>
            <button class="btn btn-ghost" type="button" (click)="reset()">Nuovo inserimento</button>
          </div>
        </section>
      } @else {
        <form (ngSubmit)="submit()" class="form">
          <!-- Lettura -->
          <section class="card">
            <div class="card-header">
              <div class="card-title">Contatore del metano</div>
              <label class="toggle small">
                <input type="checkbox" [(ngModel)]="withReading" name="withReading" /> Inserisci lettura
              </label>
            </div>
            @if (withReading) {
              <div class="field">
                <label for="value">Valore letto (m³)</label>
                <input id="value" name="value" class="input reading-input num" inputmode="decimal" autocomplete="off"
                       placeholder="es. 1234,567" [ngModel]="valueText()" (ngModelChange)="valueText.set($event ?? '')" />
                @if (last(); as l) {
                  <span class="hint">Ultima: <b>{{ l.value | num: 3 }} m³</b> · {{ relative(l.readAt) }}
                    @if (delta() !== null) { · <b [class.neg]="delta()! < 0">{{ delta()! >= 0 ? '+' : '' }}{{ delta() | num: 3 }} m³</b> }
                  </span>
                } @else {
                  <span class="hint">Inserisci tutte le cifre, compresi i decimali (le cifre rosse).</span>
                }
              </div>
              <div class="field" style="margin-top: 14px">
                <label for="readAt">Data e ora della lettura</label>
                <input id="readAt" name="readAt" class="input" type="datetime-local" [(ngModel)]="readAt" (ngModelChange)="onReadAtChange($event)" />
              </div>
            } @else {
              <div class="field">
                <label for="date">Giorno del diario</label>
                <input id="date" name="date" class="input" type="date" [ngModel]="date()" (ngModelChange)="setDate($event)" />
              </div>
            }
          </section>

          <!-- Diario -->
          <section class="card">
            <div class="card-header">
              <div>
                <div class="card-title">Com'è andata la giornata?</div>
                <div class="card-caption">{{ date() | day: 'long' }} · valori approssimativi vanno benissimo</div>
              </div>
              @if (existingLog()) { <span class="badge info">già compilato</span> }
            </div>
            <div class="steppers">
              <app-stepper label="Docce" icon="shower" color="var(--temp)" [max]="15" [(value)]="showers" />
              <app-stepper label="Camino" hint="ore circa" icon="flame" color="var(--fire)" unit="h" [step]="0.5" [decimals]="1" [(value)]="fire" />
              <app-stepper label="Split sala" hint="vicino al termostato" icon="wind" color="var(--split)" unit="h" [step]="0.5" [decimals]="1" [(value)]="splitLiving" />
              <app-stepper label="Split studio" hint="ore circa" icon="wind" color="var(--split)" unit="h" [step]="0.5" [decimals]="1" [(value)]="splitStudy" />
            </div>

            <button type="button" class="more" (click)="showThermostat.set(!showThermostat())">
              <app-icon name="thermo" [size]="16" /> Hai cambiato il termostato?
            </button>
            @if (showThermostat()) {
              <div class="thermo">
                <div class="field">
                  <label for="spd">Giorno (°C)</label>
                  <input id="spd" name="spd" class="input" type="number" step="0.5" min="10" max="28" placeholder="invariato" [(ngModel)]="setpointDay" />
                </div>
                <div class="field">
                  <label for="spn">Notte (°C)</label>
                  <input id="spn" name="spn" class="input" type="number" step="0.5" min="10" max="28" placeholder="invariato" [(ngModel)]="setpointNight" />
                </div>
                <p class="hint small faint">Compila solo se hai cambiato le impostazioni: il valore resta valido anche per i giorni successivi.</p>
              </div>
            }

            <div class="field" style="margin-top: 12px">
              <label for="note">Note</label>
              <textarea id="note" name="note" class="input" rows="2" placeholder="es. ospiti a cena, finestre aperte…" [(ngModel)]="note"></textarea>
            </div>
          </section>

          @if (error()) { <div class="alert error">{{ error() }}</div> }

          <button class="btn btn-accent btn-block submit" type="submit" [disabled]="saving() || (withReading && parsedValue() === null)">
            {{ saving() ? 'Salvataggio…' : 'Salva' }}
          </button>
        </form>
      }
    </div>
  `,
  styles: `
    .narrow { max-width: 640px; }
    .form { display: flex; flex-direction: column; gap: 16px; }
    .reading-input { height: 60px; font-size: 28px; font-weight: 700; letter-spacing: 0.02em; }
    .neg { color: var(--bad); }
    .toggle { display: inline-flex; align-items: center; gap: 6px; color: var(--text-2); cursor: pointer; }
    .steppers > * + * { border-top: 1px solid var(--border); }
    .more {
      appearance: none; border: 0; background: none; color: var(--text-2); font: inherit; font-size: 13px; font-weight: 600;
      display: inline-flex; align-items: center; gap: 6px; padding: 8px 0; cursor: pointer;
    }
    .thermo { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; .hint { grid-column: 1 / -1; } }
    .submit { height: 54px; font-size: 16px; position: sticky; bottom: calc(var(--nav-h) + var(--safe-bottom) + 12px); }
    @media (min-width: 960px) { .submit { position: static; } }
    .done { text-align: center; display: flex; flex-direction: column; align-items: center; gap: 10px; padding: 28px 20px; }
    .check { width: 56px; height: 56px; border-radius: 50%; background: var(--good-soft); color: var(--good); display: grid; place-items: center; }
    .result-grid { display: grid; grid-template-columns: repeat(3, 1fr); gap: 12px; width: 100%; margin: 8px 0; }
    .rv { font-size: 20px; font-weight: 700; }
    .verdict { padding: 10px 14px; border-radius: 12px; background: var(--surface-2); }
    .verdict.good { background: var(--good-soft); color: var(--good); }
    .verdict.bad { background: var(--warn-soft); color: var(--warn); }
    .actions { display: flex; gap: 10px; flex-wrap: wrap; justify-content: center; margin-top: 8px; }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EntryPage {
  private readonly api = inject(Api);

  withReading = true;
  readAt = isoDateTime(new Date());
  setpointDay: number | null = null;
  setpointNight: number | null = null;
  note = '';

  readonly date = signal(isoDate(new Date()));
  readonly showers = signal(0);
  readonly fire = signal(0);
  readonly splitLiving = signal(0);
  readonly splitStudy = signal(0);
  readonly showThermostat = signal(false);
  readonly existingLog = signal(false);
  readonly last = signal<Reading | null>(null);
  readonly saving = signal(false);
  readonly error = signal('');
  readonly result = signal<EntryResponse | null>(null);
  readonly valueText = signal('');

  readonly parsedValue = computed(() => {
    const v = this.valueText().trim().replace(/\s/g, '').replace(',', '.');
    if (!v) return null;
    const n = Number(v);
    return Number.isFinite(n) && n >= 0 ? n : null;
  });
  readonly delta = computed(() => {
    const v = this.parsedValue();
    const l = this.last();
    return v !== null && l ? v - l.value : null;
  });

  constructor() {
    this.api.readings().subscribe(r => this.last.set(r[0] ?? null));
    this.loadLog();
  }

  onReadAtChange(v: string): void {
    if (v && v.length >= 10) this.setDate(v.slice(0, 10));
  }

  setDate(d: string): void {
    if (!d || d === this.date()) return;
    this.date.set(d);
    this.loadLog();
  }

  private loadLog(): void {
    const clear = () => {
      this.existingLog.set(false);
      this.showers.set(0);
      this.fire.set(0);
      this.splitLiving.set(0);
      this.splitStudy.set(0);
      this.setpointDay = null;
      this.setpointNight = null;
      this.note = '';
    };
    this.api.log(this.date()).subscribe({
      next: l => {
        if (!l) { clear(); return; } // nessun diario per questo giorno
        this.existingLog.set(true);
        this.showers.set(l.showers);
        this.fire.set(l.fireplaceHours);
        this.splitLiving.set(l.splitLivingHours);
        this.splitStudy.set(l.splitStudyHours);
        this.setpointDay = l.setpointDay;
        this.setpointNight = l.setpointNight;
        this.note = l.note ?? '';
        if (l.setpointDay || l.setpointNight) this.showThermostat.set(true);
      },
      error: clear,
    });
  }

  submit(): void {
    this.saving.set(true);
    this.error.set('');
    this.api.entry({
      date: this.date(),
      readAt: this.withReading ? this.readAt : null,
      value: this.withReading ? this.parsedValue() : null,
      showers: this.showers(),
      fireplaceHours: this.fire(),
      splitLivingHours: this.splitLiving(),
      splitStudyHours: this.splitStudy(),
      setpointDay: this.setpointDay || null,
      setpointNight: this.setpointNight || null,
      note: this.note || null,
    }).subscribe({
      next: r => {
        this.result.set(r);
        this.saving.set(false);
        window.scrollTo({ top: 0 });
      },
      error: e => {
        this.error.set(errorMessage(e));
        this.saving.set(false);
      },
    });
  }

  reset(): void {
    this.result.set(null);
    this.valueText.set('');
    this.readAt = isoDateTime(new Date());
    this.date.set(isoDate(new Date()));
    this.api.readings().subscribe(r => this.last.set(r[0] ?? null));
    this.loadLog();
  }

  relative(s: string): string { return relativeDays(s); }
}
