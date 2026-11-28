import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Api } from '../core/api';
import { errorMessage } from '../core/auth';
import { EurPipe, NumPipe, isoDate, num } from '../core/format';
import { Consumption, Granularity, Period } from '../core/models';
import { Chart, ChartTheme, OptionsBuilder, axisStyle, baseOptions } from '../shared/chart';

type Range = '30d' | '90d' | 'season' | 'all';

function periodChart(periods: Period[]): OptionsBuilder {
  return (t: ChartTheme) => {
    const ax = axisStyle(t);
    return {
      ...baseOptions(t),
      grid: { left: 4, right: 4, top: 40, bottom: periods.length > 20 ? 40 : 4, containLabel: true },
      dataZoom: periods.length > 20 ? [{ type: 'inside', startValue: periods.length - 20 }, { type: 'slider', height: 18, bottom: 4, startValue: periods.length - 20, borderColor: t.border, textStyle: { color: t.text3 } }] : [],
      xAxis: { type: 'category', data: periods.map(p => p.label), ...ax, splitLine: { show: false } },
      yAxis: [
        { type: 'value', name: 'm³', nameTextStyle: { color: t.text3, fontSize: 11 }, ...ax },
        { type: 'value', name: '°C', nameTextStyle: { color: t.text3, fontSize: 11 }, ...ax, splitLine: { show: false } },
      ],
      tooltip: {
        ...(baseOptions(t)['tooltip'] as object),
        formatter: (ps: { dataIndex: number }[]) => {
          const p = periods[ps[0].dataIndex];
          const rows = [`<b>${p.label}</b>`, `Metano: <b>${num(p.gas, 2)} m³</b> · € ${num(p.cost, 2)}`];
          if (p.expected !== null) rows.push(`Previsto: ${num(p.expected, 2)} m³`);
          if (p.tMean !== null) rows.push(`Temperatura media: ${num(p.tMean, 1)} °C · ${num(p.hdd, 0)} gradi giorno`);
          if (p.hdd > 5) rows.push(`Indice: ${num(p.gas / p.hdd, 2)} m³/GG`);
          if (p.estimatedShare > 0) rows.push(`<span style="opacity:.7">${num(p.estimatedShare * 100, 0)}% dei giorni stimati</span>`);
          return rows.join('<br>');
        },
      },
      series: [
        {
          name: 'Metano', type: 'bar', barMaxWidth: 32,
          data: periods.map(p => ({
            value: p.gas,
            itemStyle: {
              color: p.estimatedShare >= 0.5 ? t.gasSoft : t.gas,
              borderColor: t.gas, borderWidth: p.estimatedShare >= 0.5 ? 1 : 0, borderType: 'dashed',
              borderRadius: [5, 5, 0, 0],
            },
          })),
        },
        {
          name: 'Previsto', type: 'line', data: periods.map(p => p.expected), symbol: 'circle', symbolSize: 5,
          lineStyle: { color: t.expected, type: 'dashed', width: 1.5 }, itemStyle: { color: t.expected },
        },
        {
          name: 'Temperatura', type: 'line', yAxisIndex: 1, data: periods.map(p => p.tMean), smooth: true, symbol: 'none',
          lineStyle: { color: t.temp, width: 2 }, itemStyle: { color: t.temp },
        },
      ],
    };
  };
}

@Component({
  selector: 'app-consumption',
  imports: [Chart, NumPipe, EurPipe],
  template: `
    <div class="page">
      <header class="page-header">
        <div>
          <h1>Consumi</h1>
          <p class="subtitle">Metano per giorno, settimana e mese</p>
        </div>
        <div class="controls">
          <div class="segmented">
            @for (g of granularities; track g.value) {
              <button type="button" [class.active]="granularity() === g.value" (click)="setGranularity(g.value)">{{ g.label }}</button>
            }
          </div>
          <div class="segmented">
            @for (r of ranges; track r.value) {
              <button type="button" [class.active]="range() === r.value" (click)="setRange(r.value)">{{ r.label }}</button>
            }
          </div>
        </div>
      </header>

      @if (error()) { <div class="alert error">{{ error() }}</div> }

      @if (data(); as d) {
        <div class="grid grid-kpi">
          <div class="card"><div class="card-caption">Metano</div><div class="kv num">{{ d.totals.gas | num: 1 }} <small>m³</small></div></div>
          <div class="card"><div class="card-caption">Costo</div><div class="kv num">{{ d.totals.cost | eur }}</div></div>
          <div class="card"><div class="card-caption">Gradi giorno</div><div class="kv num">{{ d.totals.hdd | num: 0 }}</div></div>
          <div class="card">
            <div class="card-caption">Indice m³/GG</div>
            <div class="kv num">{{ d.totals.gasPerHdd | num: 2 }}</div>
            @if (d.totals.expectedGas; as e) {
              <div class="small" [class.bad-text]="d.totals.gas > e * 1.05" [class.good-text]="d.totals.gas < e * 0.95">
                {{ (d.totals.gas / e - 1) * 100 | num: 0 }}% vs previsto
              </div>
            }
          </div>
        </div>

        <section class="card">
          @if (d.periods.length > 0) {
            <app-chart [options]="chart()" [height]="340" />
          } @else {
            <div class="empty"><p>Nessun dato nel periodo. Servono almeno due letture.</p></div>
          }
        </section>

        @if (d.periods.length > 0) {
          <section class="card">
            <div class="table-wrap">
              <table class="table">
                <thead>
                  <tr>
                    <th>Periodo</th><th class="right">m³</th><th class="right">Previsto</th><th class="right">°C</th>
                    <th class="right">GG</th><th class="right">m³/GG</th><th class="right">€</th>
                  </tr>
                </thead>
                <tbody>
                  @for (p of reversed(); track p.key) {
                    <tr>
                      <td>{{ p.label }} @if (p.estimatedShare > 0) { <span class="badge" title="Contiene giorni stimati">stima</span> }</td>
                      <td class="right"><b>{{ p.gas | num: 2 }}</b></td>
                      <td class="right muted">{{ p.expected | num: 2 }}</td>
                      <td class="right">{{ p.tMean | num: 1 }}</td>
                      <td class="right">{{ p.hdd | num: 0 }}</td>
                      <td class="right">{{ p.hdd > 5 ? (p.gas / p.hdd | num: 2) : '—' }}</td>
                      <td class="right">{{ p.cost | num: 2 }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          </section>
        }
      } @else if (!error()) {
        <div class="skeleton" style="height: 420px"></div>
      }
    </div>
  `,
  styles: `
    .controls { display: flex; gap: 8px; flex-wrap: wrap; }
    .kv { font-size: 22px; font-weight: 700; margin-top: 4px; small { font-size: 13px; color: var(--text-2); font-weight: 500; } }
    .bad-text { color: var(--bad); }
    .good-text { color: var(--good); }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConsumptionPage {
  private readonly api = inject(Api);
  readonly granularities: { value: Granularity; label: string }[] = [
    { value: 'day', label: 'Giorno' }, { value: 'week', label: 'Settimana' }, { value: 'month', label: 'Mese' },
  ];
  readonly ranges: { value: Range; label: string }[] = [
    { value: '30d', label: '30 gg' }, { value: '90d', label: '3 mesi' }, { value: 'season', label: 'Stagione' }, { value: 'all', label: 'Tutto' },
  ];
  readonly granularity = signal<Granularity>('day');
  readonly range = signal<Range>('30d');
  readonly data = signal<Consumption | null>(null);
  readonly error = signal('');
  readonly chart = computed(() => periodChart(this.data()?.periods ?? []));
  readonly reversed = computed(() => [...(this.data()?.periods ?? [])].reverse());

  constructor() { this.load(); }

  setGranularity(g: Granularity): void {
    this.granularity.set(g);
    if (g === 'month' && (this.range() === '30d' || this.range() === '90d')) this.range.set('all');
    if (g === 'week' && this.range() === '30d') this.range.set('90d');
    this.load();
  }

  setRange(r: Range): void { this.range.set(r); this.load(); }

  private load(): void {
    const now = new Date();
    let from: string | undefined;
    switch (this.range()) {
      case '30d': from = isoDate(new Date(now.getTime() - 29 * 86400000)); break;
      case '90d': from = isoDate(new Date(now.getTime() - 89 * 86400000)); break;
      case 'season': from = isoDate(new Date(now.getMonth() >= 8 ? now.getFullYear() : now.getFullYear() - 1, 8, 1)); break;
    }
    this.error.set('');
    this.api.consumption(this.granularity(), from).subscribe({
      next: d => this.data.set(d),
      error: e => this.error.set(errorMessage(e)),
    });
  }
}
