import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Api } from '../core/api';
import { errorMessage } from '../core/auth';
import { EurPipe, NumPipe, confidenceLabel, dayLabel, num } from '../core/format';
import { Analysis, Confidence, Effect, ResidualGroup } from '../core/models';
import { Chart, ChartTheme, OptionsBuilder, axisStyle, baseOptions } from '../shared/chart';
import { Icon } from '../shared/icon';

function signatureChart(a: Analysis): OptionsBuilder {
  return (t: ChartTheme) => {
    const ax = axisStyle(t);
    const group = (pred: (p: Analysis['signature'][number]) => boolean) =>
      a.signature.filter(pred).map(p => ({ value: [p.tMean, p.gas], date: p.date, estimated: p.estimated }));
    return {
      ...baseOptions(t),
      tooltip: {
        ...(baseOptions(t)['tooltip'] as object),
        trigger: 'item',
        formatter: (p: { seriesName: string; data: { value: number[]; date?: string; estimated?: boolean } | number[] }) => {
          const d = p.data as { value: number[]; date?: string; estimated?: boolean };
          if (!d.date) return `Modello: ${num(d.value?.[1] ?? (p.data as number[])[1], 2)} m³ a ${num((p.data as number[])[0] ?? d.value[0], 1)} °C`;
          return `<b>${dayLabel(d.date, { weekday: 'short', day: 'numeric', month: 'short' })}</b><br>${num(d.value[1], 2)} m³ · ${num(d.value[0], 1)} °C<br><span style="opacity:.7">${p.seriesName}${d.estimated ? ' · stimato' : ''}</span>`;
        },
      },
      xAxis: { type: 'value', name: 'Temperatura media °C', nameLocation: 'middle', nameGap: 28, nameTextStyle: { color: t.text3, fontSize: 11 }, ...ax, scale: true },
      yAxis: { type: 'value', name: 'm³/giorno', nameTextStyle: { color: t.text3, fontSize: 11 }, ...ax, min: 0 },
      grid: { left: 4, right: 12, top: 40, bottom: 28, containLabel: true },
      series: [
        { name: 'Giorni normali', type: 'scatter', symbolSize: 9, data: group(p => !p.fireplace && !p.split), itemStyle: { color: t.gas, opacity: 0.75 } },
        { name: 'Con camino', type: 'scatter', symbolSize: 10, symbol: 'diamond', data: group(p => p.fireplace), itemStyle: { color: t.fire } },
        { name: 'Con split', type: 'scatter', symbolSize: 10, symbol: 'triangle', data: group(p => p.split && !p.fireplace), itemStyle: { color: t.split } },
        {
          name: 'Modello', type: 'line', showSymbol: false, data: a.signatureLine.map(l => [l.t, l.gas]),
          lineStyle: { color: t.text2, width: 2, type: 'dashed' }, itemStyle: { color: t.text2 },
        },
      ],
    };
  };
}

function timelineChart(groups: ResidualGroup[], color: string): OptionsBuilder {
  return (t: ChartTheme) => {
    const ax = axisStyle(t);
    return {
      ...baseOptions(t),
      legend: { show: false },
      grid: { left: 4, right: 4, top: 16, bottom: 4, containLabel: true },
      xAxis: { type: 'category', data: groups.map(g => g.label), ...ax, splitLine: { show: false }, axisLabel: { ...ax.axisLabel, interval: 0, fontSize: 10 } },
      yAxis: { type: 'value', name: 'm³', ...ax },
      tooltip: {
        ...(baseOptions(t)['tooltip'] as object),
        formatter: (ps: { dataIndex: number }[]) => {
          const g = groups[ps[0].dataIndex];
          return `<b>${g.label}</b><br>${g.avgResidual === null ? 'nessun dato' : `${g.avgResidual > 0 ? '+' : ''}${num(g.avgResidual, 2)} m³ rispetto al previsto`}<br><span style="opacity:.7">${g.days} giorni</span>`;
        },
      },
      series: [{
        type: 'bar', barMaxWidth: 40,
        data: groups.map((g, i) => ({
          value: g.avgResidual,
          itemStyle: { color: i === 0 ? t.expected : (g.avgResidual ?? 0) > 0 ? t.bad : t.good, borderRadius: 5 },
        })),
        markLine: { silent: true, symbol: 'none', data: [{ yAxis: 0 }], lineStyle: { color: t.text3, type: 'solid' }, label: { show: false } },
      }],
    };
  };
}

function heatCostChart(a: Analysis): OptionsBuilder {
  return (t: ChartTheme) => {
    const ax = axisStyle(t);
    const line = (name: string, color: string, sel: (p: Analysis['heatCosts'][number]) => number) => ({
      name, type: 'line', smooth: true, symbol: 'none', data: a.heatCosts.map(p => [p.t, sel(p)]),
      lineStyle: { color, width: 2.5 }, itemStyle: { color },
    });
    return {
      ...baseOptions(t),
      tooltip: {
        ...(baseOptions(t)['tooltip'] as object),
        axisPointer: { type: 'line', lineStyle: { color: t.border } },
        valueFormatter: (v: number) => `€ ${num(v, 3)}/kWh`,
      },
      xAxis: { type: 'value', name: 'Temperatura esterna °C', nameLocation: 'middle', nameGap: 28, nameTextStyle: { color: t.text3, fontSize: 11 }, ...ax, min: -4, max: 18 },
      yAxis: { type: 'value', name: '€/kWh di calore', nameTextStyle: { color: t.text3, fontSize: 11 }, ...ax, min: 0 },
      grid: { left: 4, right: 12, top: 40, bottom: 28, containLabel: true },
      series: [line('Metano', t.gas, p => p.gas), line('Split', t.split, p => p.split), line('Legna', t.fire, p => p.wood)],
    };
  };
}

@Component({
  selector: 'app-analysis',
  imports: [Chart, Icon, NumPipe, EurPipe],
  template: `
    <div class="page">
      <header class="page-header">
        <div>
          <h1>Analisi</h1>
          <p class="subtitle">Cosa influenza davvero i consumi di metano</p>
        </div>
        @if (data(); as a) {
          <span class="badge" [class.good]="a.model.available">
            @if (a.model.available) {
              Modello su {{ a.model.intervals }} letture · R² {{ a.model.r2 | num: 2 }}
            } @else {
              Modello in apprendimento
            }
          </span>
        }
      </header>

      @if (error()) { <div class="alert error">{{ error() }}</div> }

      @if (data(); as a) {
        @if (!a.model.available) {
          <div class="alert info">
            Il modello statistico si attiva dopo qualche lettura (ne servono ancora circa {{ a.model.readingsNeeded }}).
            Camino e split vengono valutati quando ci sono almeno 3 giorni con e 3 senza: fino ad allora vedi i confronti teorici.
          </div>
        }

        <!-- Indici -->
        <div class="grid grid-kpi">
          <div class="card">
            <div class="card-caption">m³ per grado giorno</div>
            <div class="kv num">{{ a.gasPerHdd | num: 2 }}</div>
            <div class="small faint">{{ a.gasPerHddPer100M2 | num: 2 }} per 100 m² · base {{ a.model.baseTemperature | num: 1 }} °C</div>
          </div>
          <div class="card">
            <div class="card-caption">Quota fissa (acqua calda)</div>
            <div class="kv num">{{ a.baseloadPerDay | num: 2 }} <small>m³/g</small></div>
            <div class="small faint">consumo indipendente dal freddo</div>
          </div>
          <div class="card">
            <div class="card-caption">Per doccia</div>
            <div class="kv num">{{ a.gasPerShower | num: 2 }} <small>m³</small></div>
            <div class="small faint">{{ (a.gasPerShower ?? 0) * gasPrice() | eur }} a doccia</div>
          </div>
          <div class="card">
            <div class="card-caption">Precisione del modello</div>
            <div class="kv num">± {{ a.dailyStdError | num: 2 }} <small>m³/g</small></div>
            <div class="small faint">errore tipico giornaliero</div>
          </div>
        </div>

        <!-- Effetti -->
        <div class="grid effects">
          @for (e of a.effects; track e.key) {
            <section class="card effect">
              <div class="effect-head">
                <span class="eico" [class]="'k-' + e.key"><app-icon [name]="effectIcon(e.key)" [size]="18" /></span>
                <div>
                  <h3>{{ e.title }}</h3>
                  @if (e.key !== 'setpoint') { <div class="faint small">{{ e.daysWithUsage }} giorni di utilizzo registrati</div> }
                </div>
              </div>
              @if (e.value !== null) {
                <div class="effect-value num" [class.good-text]="e.value < 0" [class.bad-text]="e.value > 0">
                  {{ e.value > 0 ? '+' : '' }}{{ e.value | num: 2 }} <small>{{ e.key === 'setpoint' ? 'm³/g per °C' : 'm³/ora' }}</small>
                </div>
                <div class="small muted">± {{ e.stdError | num: 2 }} · {{ confidence(e.confidence) }}</div>
                @if (e.netEurPerHour !== null) {
                  <div class="net" [class.good]="e.netEurPerHour > 0.02" [class.bad]="e.netEurPerHour < -0.02">
                    {{ e.netEurPerHour > 0 ? 'Risparmi' : 'Spendi' }} {{ abs(e.netEurPerHour) | eur }} per ora
                    <span class="faint">(metano vs {{ e.key === 'fireplace' ? 'legna' : 'elettricità' }})</span>
                  </div>
                }
              } @else {
                <p class="small muted">Dati insufficienti: registra le ore di utilizzo per qualche giorno.</p>
              }
              <p class="small faint desc">{{ e.description }}</p>
            </section>
          }
        </div>

        <!-- Firma energetica -->
        <section class="card">
          <div class="card-header">
            <div>
              <div class="card-title">Firma energetica</div>
              <div class="card-caption">Consumo giornaliero in funzione della temperatura esterna. I punti sopra la linea sono giorni in cui hai consumato più del previsto.</div>
            </div>
          </div>
          @if (a.signature.length > 0) {
            <app-chart [options]="signature()" [height]="340" />
          } @else {
            <p class="muted small">Ancora nessun giorno completo.</p>
          }
        </section>

        <div class="grid grid-2">
          <section class="card">
            <div class="card-title">Camino: effetto nel tempo</div>
            <div class="card-caption">Consumo medio rispetto al previsto (solo temperatura e docce) il giorno dell'accensione e nei giorni successivi. Barre rosse = più metano.</div>
            <app-chart [options]="fireTimeline()" [height]="220" />
          </section>
          <section class="card">
            <div class="card-title">Split sala: effetto nel tempo</div>
            <div class="card-caption">Lo split vicino al termostato può spegnere il pavimento nel resto della casa.</div>
            <app-chart [options]="splitTimeline()" [height]="220" />
          </section>
        </div>

        <section class="card">
          <div class="card-header">
            <div>
              <div class="card-title">Quanto costa 1 kWh di calore</div>
              <div class="card-caption">Con i tuoi prezzi. Lo split rende di più quando fuori è meno freddo. Non considera l'effetto sul termostato: per quello guarda gli effetti misurati sopra.</div>
            </div>
          </div>
          <app-chart [options]="heatCosts()" [height]="280" />
        </section>

        @if (a.coefficients.length > 0) {
          <section class="card">
            <div class="card-title" style="margin-bottom: 8px">Coefficienti del modello</div>
            <div class="table-wrap">
              <table class="table">
                <thead><tr><th>Variabile</th><th class="right">Valore</th><th class="right">±</th><th>Affidabilità</th></tr></thead>
                <tbody>
                  @for (c of a.coefficients; track c.key) {
                    <tr>
                      <td>{{ c.label }}</td>
                      <td class="right"><b>{{ c.value | num: 3 }}</b></td>
                      <td class="right muted">{{ c.stdError | num: 3 }}</td>
                      <td><span class="badge" [class.good]="c.confidence === 'high'" [class.warn]="c.confidence === 'medium'">{{ confidence(c.confidence) }}</span></td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          </section>
        }
      } @else if (!error()) {
        <div class="skeleton" style="height: 480px"></div>
      }
    </div>
  `,
  styles: `
    .kv { font-size: 24px; font-weight: 700; margin: 4px 0 2px; small { font-size: 13px; color: var(--text-2); font-weight: 500; } }
    .effects { grid-template-columns: repeat(auto-fit, minmax(240px, 1fr)); }
    .effect { display: flex; flex-direction: column; gap: 6px; }
    .effect-head { display: flex; gap: 10px; align-items: center; margin-bottom: 4px; }
    .eico { width: 34px; height: 34px; border-radius: 10px; display: grid; place-items: center; background: var(--surface-2); color: var(--text-2); }
    .k-fireplace { color: var(--fire); }
    .k-splitLiving, .k-splitStudy { color: var(--split); }
    .k-setpoint { color: var(--temp); }
    .effect-value { font-size: 26px; font-weight: 700; small { font-size: 13px; font-weight: 500; color: var(--text-2); } }
    .good-text { color: var(--good); }
    .bad-text { color: var(--bad); }
    .net { font-size: 13px; font-weight: 600; padding: 8px 10px; border-radius: 10px; background: var(--surface-2); }
    .net.good { background: var(--good-soft); color: var(--good); }
    .net.bad { background: var(--bad-soft); color: var(--bad); }
    .desc { margin-top: auto; padding-top: 6px; }
    .card-caption { margin-bottom: 8px; }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AnalysisPage {
  private readonly api = inject(Api);
  readonly data = signal<Analysis | null>(null);
  readonly error = signal('');
  readonly gasPrice = signal(1.1);

  readonly signature = computed(() => signatureChart(this.data()!));
  readonly fireTimeline = computed(() => timelineChart(this.data()?.fireplaceTimeline ?? [], 'fire'));
  readonly splitTimeline = computed(() => timelineChart(this.data()?.splitLivingTimeline ?? [], 'split'));
  readonly heatCosts = computed(() => heatCostChart(this.data()!));

  constructor() {
    this.api.analysis().subscribe({ next: a => this.data.set(a), error: e => this.error.set(errorMessage(e)) });
    this.api.settings().subscribe(s => this.gasPrice.set(s.gasPricePerM3));
  }

  confidence(c: Confidence | null): string { return c ? confidenceLabel[c] : ''; }
  abs(v: number): number { return Math.abs(v); }
  effectIcon(key: Effect['key']): string {
    return key === 'fireplace' ? 'flame' : key === 'setpoint' ? 'thermo' : 'wind';
  }
}
