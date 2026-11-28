import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../core/api';
import { errorMessage } from '../core/auth';
import { DayPipe, EurPipe, NumPipe, dayLabel, num, relativeDays } from '../core/format';
import { Dashboard, DaySeries } from '../core/models';
import { AdviceCard } from '../shared/advice-card';
import { Chart, ChartTheme, OptionsBuilder, axisStyle, baseOptions } from '../shared/chart';
import { Icon } from '../shared/icon';

export function dailyChart(days: DaySeries[], showTemp = true): OptionsBuilder {
  return (t: ChartTheme) => {
    const ax = axisStyle(t);
    return {
      ...baseOptions(t),
      grid: { left: 4, right: 4, top: 40, bottom: 4, containLabel: true },
      xAxis: {
        type: 'category',
        data: days.map(d => dayLabel(d.date, { day: 'numeric', month: 'short' })),
        ...ax,
        splitLine: { show: false },
      },
      yAxis: [
        { type: 'value', name: 'm³', nameTextStyle: { color: t.text3, fontSize: 11 }, ...ax },
        ...(showTemp ? [{ type: 'value', name: '°C', nameTextStyle: { color: t.text3, fontSize: 11 }, ...ax, splitLine: { show: false } }] : []),
      ],
      tooltip: {
        ...(baseOptions(t)['tooltip'] as object),
        formatter: (ps: { dataIndex: number }[]) => {
          const d = days[ps[0].dataIndex];
          const rows = [
            `<b>${dayLabel(d.date, { weekday: 'long', day: 'numeric', month: 'long' })}</b>`,
            `Metano: <b>${num(d.gas, 2)} m³</b>${d.estimated ? ' <span style="opacity:.6">(stimato)</span>' : ''}`,
          ];
          if (d.expected !== null) rows.push(`Previsto: ${num(d.expected, 2)} m³`);
          if (d.tMean !== null) rows.push(`Temperatura media: ${num(d.tMean, 1)} °C`);
          const extra = [
            d.showers ? `${num(d.showers, 0)} docce` : '',
            d.fireplace ? `camino ${num(d.fireplace, 1)} h` : '',
            d.splitLiving ? `split sala ${num(d.splitLiving, 1)} h` : '',
            d.splitStudy ? `split studio ${num(d.splitStudy, 1)} h` : '',
          ].filter(Boolean);
          if (extra.length) rows.push(`<span style="opacity:.7">${extra.join(' · ')}</span>`);
          return rows.join('<br>');
        },
      },
      series: [
        {
          name: 'Metano',
          type: 'bar',
          barMaxWidth: 22,
          data: days.map(d => ({
            value: d.gas,
            itemStyle: {
              color: d.estimated ? t.gasSoft : t.gas,
              borderColor: d.estimated ? t.gas : 'transparent',
              borderType: 'dashed',
              borderWidth: d.estimated ? 1 : 0,
              borderRadius: [5, 5, 0, 0],
            },
          })),
        },
        {
          name: 'Previsto',
          type: 'line',
          data: days.map(d => d.expected),
          symbol: 'none',
          lineStyle: { color: t.expected, type: 'dashed', width: 1.5 },
          itemStyle: { color: t.expected },
          step: 'middle',
        },
        ...(showTemp
          ? [{
              name: 'Temperatura',
              type: 'line',
              yAxisIndex: 1,
              data: days.map(d => d.tMean),
              smooth: true,
              symbol: 'none',
              lineStyle: { color: t.temp, width: 2 },
              itemStyle: { color: t.temp },
            }]
          : []),
      ],
    };
  };
}

@Component({
  selector: 'app-dashboard',
  imports: [RouterLink, Chart, AdviceCard, Icon, NumPipe, EurPipe, DayPipe],
  template: `
    <div class="page">
      <header class="page-header">
        <div>
          <h1>{{ greeting() }}</h1>
          <p class="subtitle">{{ todayLabel() }}</p>
        </div>
        @if (data()?.today; as w) {
          <div class="weather-chip">
            <app-icon name="thermo" [size]="18" />
            <span class="num"><b>{{ w.tMean | num: 1 }} °C</b> <span class="muted">media · {{ w.tMin | num: 0 }}° / {{ w.tMax | num: 0 }}°</span></span>
          </div>
        }
      </header>

      @if (error()) {
        <div class="alert error">{{ error() }} <button class="btn btn-sm btn-ghost" (click)="load()">Riprova</button></div>
      }

      @if (!data() && !error()) {
        <div class="grid grid-kpi">
          @for (i of [1, 2, 3, 4]; track i) { <div class="skeleton" style="height: 110px"></div> }
        </div>
        <div class="skeleton" style="height: 320px"></div>
      }

      @if (data(); as d) {
        @if (!d.lastReading) {
          <section class="card empty">
            <div class="icon">🔥</div>
            <h2>Iniziamo!</h2>
            <p>Inserisci la prima lettura del contatore del metano. Dalla seconda lettura in poi vedrai i consumi, e dopo qualche settimana i consigli basati sui tuoi dati.</p>
            <a class="btn btn-accent" routerLink="/inserisci"><app-icon name="plus" [size]="18" /> Inserisci la prima lettura</a>
          </section>
        } @else {
          <div class="grid grid-main">
            <div class="col">
              <!-- Ultimo intervallo -->
              <section class="card hero">
                @if (d.lastInterval; as i) {
                  <div class="hero-top">
                    <div>
                      <div class="card-caption">Consumo medio dall'ultima lettura</div>
                      <div class="big num">{{ i.perDay | num: 2 }}<span class="unit">m³/giorno</span></div>
                      <div class="muted small">
                        {{ i.gas | num: 2 }} m³ in {{ i.days | num: 1 }} giorni · {{ i.cost | eur }}
                        @if (i.tMean !== null) { · {{ i.tMean | num: 1 }} °C di media }
                      </div>
                    </div>
                    <div class="compare">
                      @if (i.deltaVsExpectedPct !== null) {
                        <span class="badge" [class]="i.deltaVsExpectedPct > 5 ? 'bad' : i.deltaVsExpectedPct < -5 ? 'good' : ''">
                          <app-icon [name]="i.deltaVsExpectedPct > 0 ? 'trendUp' : 'trendDown'" [size]="14" />
                          {{ i.deltaVsExpectedPct > 0 ? '+' : '' }}{{ i.deltaVsExpectedPct | num: 0 }}% vs previsto
                        </span>
                      }
                      @if (i.previousPerDay !== null) {
                        <span class="badge">
                          {{ i.perDay - i.previousPerDay > 0 ? '+' : '' }}{{ i.perDay - i.previousPerDay | num: 2 }} m³/g vs lettura prima
                        </span>
                      }
                    </div>
                  </div>
                } @else {
                  <div class="card-caption">Prima lettura registrata</div>
                  <p class="muted" style="margin-top: 6px">Inserisci la prossima lettura (domani più o meno alla stessa ora) per vedere il primo consumo.</p>
                }
                <div class="last-reading muted small">
                  <app-icon name="gauge" [size]="15" />
                  Ultima lettura <b class="num">{{ d.lastReading.value | num: 3 }} m³</b> · {{ relative(d.lastReading.readAt) }}
                </div>
              </section>

              <!-- KPI -->
              <div class="grid grid-kpi">
                <div class="card kpi">
                  <div class="card-caption">Questo mese</div>
                  <div class="kpi-value num">{{ d.thisMonth.gas | num: 1 }} <small>m³</small></div>
                  <div class="muted small num">{{ d.thisMonth.cost | eur }}</div>
                </div>
                <div class="card kpi">
                  <div class="card-caption">Ultimi 30 giorni</div>
                  <div class="kpi-value num">{{ d.last30Days.gas | num: 1 }} <small>m³</small></div>
                  <div class="muted small num">{{ d.last30Days.cost | eur }}</div>
                </div>
                <div class="card kpi">
                  <div class="card-caption">Stagione (dal 1° set)</div>
                  <div class="kpi-value num">{{ d.season.gas | num: 0 }} <small>m³</small></div>
                  <div class="muted small num">{{ d.season.cost | eur }}</div>
                </div>
                <div class="card kpi">
                  <div class="card-caption" title="Metri cubi per grado giorno: misura l'efficienza indipendentemente dal freddo">Indice m³ / grado giorno</div>
                  <div class="kpi-value num">{{ d.last30Days.gasPerHdd | num: 2 }}</div>
                  <div class="muted small">ultimi 30 giorni · {{ d.last30Days.hdd | num: 0 }} GG</div>
                </div>
              </div>

              <!-- Grafico 30 giorni -->
              <section class="card">
                <div class="card-header">
                  <div>
                    <div class="card-title">Ultimi 30 giorni</div>
                    <div class="card-caption">Barre tratteggiate = giorni stimati (lettura saltata)</div>
                  </div>
                  <a class="btn btn-sm btn-ghost" routerLink="/consumi">Dettaglio</a>
                </div>
                @if (d.recent.length > 0) {
                  <app-chart [options]="chart()" [height]="300" />
                } @else {
                  <p class="muted small">Servono almeno due letture a un giorno di distanza.</p>
                }
              </section>

              <!-- Previsioni -->
              @if (d.forecast.length > 0) {
                <section class="card">
                  <div class="card-header">
                    <div class="card-title">Prossimi giorni</div>
                    @if (d.model.available) { <div class="card-caption">consumo previsto dal modello</div> }
                  </div>
                  <div class="forecast">
                    @for (f of d.forecast; track f.date) {
                      <div class="fday">
                        <div class="faint small">{{ f.date | day: 'weekday' }}</div>
                        <div class="ftemp num">{{ f.tMean | num: 0 }}°</div>
                        <div class="faint small num">{{ f.tMin | num: 0 }}° / {{ f.tMax | num: 0 }}°</div>
                        @if (f.expectedGas !== null) { <div class="fgas num">{{ f.expectedGas | num: 1 }} m³</div> }
                      </div>
                    }
                  </div>
                </section>
              }
            </div>

            <!-- Consigli -->
            <aside class="col">
              <section class="card">
                <div class="card-header">
                  <div class="card-title">Consigli</div>
                  <span class="badge" [class.good]="d.model.available">
                    {{ d.model.available ? 'Modello attivo' : 'In apprendimento' }}
                  </span>
                </div>
                @if (!d.model.available) {
                  <div class="learning small">
                    <app-icon name="sparkles" [size]="16" />
                    <span>
                      Servono ancora circa <b>{{ d.model.readingsNeeded }}</b> letture per stimare il tuo modello di consumo.
                      Nel frattempo i consigli sono teorici.
                    </span>
                  </div>
                }
                <div class="advice-list">
                  @for (a of d.advice; track a.id) { <app-advice-card [advice]="a" /> }
                </div>
              </section>
            </aside>
          </div>
        }
      }
    </div>
  `,
  styles: `
    .col { display: flex; flex-direction: column; gap: 16px; min-width: 0; }
    .weather-chip {
      display: inline-flex; align-items: center; gap: 8px; padding: 8px 14px; border-radius: 999px;
      background: var(--surface); border: 1px solid var(--border); color: var(--temp);
      span { color: var(--text); }
    }
    .hero { display: flex; flex-direction: column; gap: 14px; }
    .hero-top { display: flex; justify-content: space-between; gap: 16px; flex-wrap: wrap; }
    .big { font-size: 44px; font-weight: 700; letter-spacing: -0.03em; line-height: 1.1; margin: 4px 0; color: var(--gas); }
    .unit { font-size: 15px; font-weight: 500; color: var(--text-2); margin-left: 6px; letter-spacing: 0; }
    .compare { display: flex; flex-direction: column; gap: 6px; align-items: flex-start; }
    @media (min-width: 720px) { .compare { align-items: flex-end; } }
    .last-reading { display: flex; align-items: center; gap: 6px; padding-top: 12px; border-top: 1px solid var(--border); }
    .kpi-value { font-size: 24px; font-weight: 700; letter-spacing: -0.02em; margin: 6px 0 2px; }
    .kpi-value small { font-size: 13px; font-weight: 500; color: var(--text-2); }
    .forecast { display: grid; grid-template-columns: repeat(6, minmax(0, 1fr)); gap: 6px; text-align: center; }
    .fday { padding: 8px 2px; border-radius: 12px; background: var(--surface-2); }
    .ftemp { font-size: 20px; font-weight: 700; color: var(--temp); }
    .fgas { margin-top: 4px; font-size: 12px; font-weight: 600; color: var(--gas); }
    .advice-list { display: flex; flex-direction: column; gap: 10px; }
    .learning {
      display: flex; gap: 8px; align-items: flex-start; padding: 10px 12px; margin-bottom: 12px;
      border-radius: 12px; background: var(--info-soft); color: var(--info);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DashboardPage {
  private readonly api = inject(Api);
  readonly data = signal<Dashboard | null>(null);
  readonly error = signal('');

  readonly chart = computed(() => dailyChart(this.data()?.recent ?? []));
  readonly greeting = computed(() => {
    const h = new Date().getHours();
    return h < 13 ? 'Buongiorno' : h < 18 ? 'Buon pomeriggio' : 'Buonasera';
  });
  readonly todayLabel = computed(() =>
    new Intl.DateTimeFormat('it-IT', { weekday: 'long', day: 'numeric', month: 'long' }).format(new Date()));

  constructor() { this.load(); }

  load(): void {
    this.error.set('');
    this.api.dashboard().subscribe({
      next: d => this.data.set(d),
      error: e => this.error.set(errorMessage(e)),
    });
  }

  relative(s: string): string { return relativeDays(s); }
}
