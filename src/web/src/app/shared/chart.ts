import {
  ChangeDetectionStrategy, Component, DestroyRef, ElementRef, afterNextRender, effect, inject, input, viewChild,
} from '@angular/core';
import * as echarts from 'echarts/core';
import { BarChart, LineChart, ScatterChart } from 'echarts/charts';
import {
  DataZoomComponent, GridComponent, LegendComponent, MarkAreaComponent, MarkLineComponent, TooltipComponent,
} from 'echarts/components';
import { CanvasRenderer } from 'echarts/renderers';

echarts.use([
  BarChart, LineChart, ScatterChart, GridComponent, TooltipComponent, LegendComponent,
  MarkLineComponent, MarkAreaComponent, DataZoomComponent, CanvasRenderer,
]);

/** Colori del tema letti dalle variabili CSS (cambiano con chiaro/scuro). */
export interface ChartTheme {
  text: string; text2: string; text3: string; border: string; surface: string;
  gas: string; gasSoft: string; temp: string; expected: string; fire: string; split: string;
  good: string; bad: string;
}

export function readTheme(): ChartTheme {
  const s = getComputedStyle(document.documentElement);
  const v = (n: string) => s.getPropertyValue(n).trim();
  return {
    text: v('--text'), text2: v('--text-2'), text3: v('--text-3'), border: v('--border'), surface: v('--surface'),
    gas: v('--gas'), gasSoft: v('--gas-soft'), temp: v('--temp'), expected: v('--expected'), fire: v('--fire'),
    split: v('--split'), good: v('--good'), bad: v('--bad'),
  };
}

/** Opzioni comuni (assi, tooltip, griglia) coerenti con il design system. */
export function baseOptions(t: ChartTheme): echarts.EChartsCoreOption {
  return {
    textStyle: { fontFamily: 'Inter, system-ui, sans-serif', color: t.text2 },
    grid: { left: 8, right: 8, top: 36, bottom: 8, containLabel: true },
    tooltip: {
      trigger: 'axis',
      backgroundColor: t.surface,
      borderColor: t.border,
      textStyle: { color: t.text, fontSize: 13 },
      axisPointer: { type: 'shadow', shadowStyle: { color: 'rgba(127,127,127,0.08)' } },
      confine: true,
    },
    legend: { top: 0, left: 0, icon: 'roundRect', itemWidth: 10, itemHeight: 10, textStyle: { color: t.text2, fontSize: 12 } },
  };
}

export function axisStyle(t: ChartTheme) {
  return {
    axisLine: { lineStyle: { color: t.border } },
    axisTick: { show: false },
    axisLabel: { color: t.text3, fontSize: 11 },
    splitLine: { lineStyle: { color: t.border, type: 'dashed' as const } },
  };
}

export type OptionsBuilder = (theme: ChartTheme) => echarts.EChartsCoreOption;

/** Wrapper minimale di ECharts: ridisegna quando cambiano le opzioni, il tema o la dimensione. */
@Component({
  selector: 'app-chart',
  template: `<div #host class="chart" [style.height.px]="height()"></div>`,
  styles: `:host { display: block; min-width: 0; } .chart { width: 100%; }`,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Chart {
  readonly options = input.required<OptionsBuilder>();
  readonly height = input(280);
  private readonly host = viewChild.required<ElementRef<HTMLDivElement>>('host');
  private chart?: echarts.ECharts;

  constructor() {
    const destroyRef = inject(DestroyRef);
    afterNextRender(() => {
      this.chart = echarts.init(this.host().nativeElement, undefined, { renderer: 'canvas' });
      this.render();
      const ro = new ResizeObserver(() => this.chart?.resize());
      ro.observe(this.host().nativeElement);
      const mq = window.matchMedia('(prefers-color-scheme: dark)');
      const onTheme = () => this.render();
      mq.addEventListener('change', onTheme);
      destroyRef.onDestroy(() => {
        ro.disconnect();
        mq.removeEventListener('change', onTheme);
        this.chart?.dispose();
      });
    });
    effect(() => {
      this.options();
      this.render();
    });
  }

  private render(): void {
    if (!this.chart) return;
    this.chart.setOption(this.options()(readTheme()), { notMerge: true });
  }
}
