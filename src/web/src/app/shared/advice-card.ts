import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { Advice } from '../core/models';
import { confidenceLabel } from '../core/format';
import { Icon } from './icon';

const ICONS: Record<string, string> = {
  fireplace: 'flame', splitStudy: 'wind', splitLiving: 'wind', setpoint: 'thermo',
  forecast: 'sun', reading: 'gauge',
};

@Component({
  selector: 'app-advice-card',
  imports: [Icon],
  template: `
    <article class="advice" [class]="'v-' + advice().verdict" (click)="open.set(!open())">
      <div class="head">
        <span class="ico"><app-icon [name]="icon()" [size]="18" /></span>
        <div class="titles">
          <div class="title-row">
            <h3>{{ advice().title }}</h3>
            @if (badge(); as b) { <span class="badge" [class]="b.cls">{{ b.text }}</span> }
          </div>
          <p class="summary">{{ advice().summary }}</p>
        </div>
      </div>
      @if (open()) {
        <p class="detail">{{ advice().detail }}</p>
        <p class="meta">
          {{ advice().source === 'data' ? 'Basato sui tuoi consumi' : 'Stima teorica (prezzi e rendimenti)' }}
          @if (advice().confidence) { · {{ confidence() }} }
        </p>
      } @else {
        <button type="button" class="more">Perché?</button>
      }
    </article>
  `,
  styles: `
    .advice {
      border: 1px solid var(--border); border-radius: 14px; padding: 14px; cursor: pointer;
      background: var(--surface); transition: border-color .15s;
      &:hover { border-color: var(--text-3); }
    }
    .head { display: flex; gap: 12px; align-items: flex-start; }
    .ico {
      width: 34px; height: 34px; border-radius: 10px; display: grid; place-items: center; flex: none;
      background: var(--surface-2); color: var(--text-2);
    }
    .v-good .ico { background: var(--good-soft); color: var(--good); }
    .v-bad .ico { background: var(--bad-soft); color: var(--bad); }
    .v-warning .ico { background: var(--warn-soft); color: var(--warn); }
    .v-info .ico { background: var(--info-soft); color: var(--info); }
    .titles { min-width: 0; flex: 1; }
    .title-row { display: flex; align-items: center; justify-content: space-between; gap: 8px; }
    h3 { font-size: 14px; }
    .summary { color: var(--text); margin-top: 2px; font-size: 14px; }
    .detail { margin-top: 10px; color: var(--text-2); font-size: 13.5px; }
    .meta { margin-top: 8px; color: var(--text-3); font-size: 12px; }
    .more {
      appearance: none; border: 0; background: none; padding: 0; margin: 6px 0 0 46px;
      color: var(--text-3); font: inherit; font-size: 12px; font-weight: 600; cursor: pointer;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AdviceCard {
  readonly advice = input.required<Advice>();
  readonly open = signal(false);
  readonly icon = computed(() => ICONS[this.advice().id] ?? 'info');
  readonly confidence = computed(() => (this.advice().confidence ? confidenceLabel[this.advice().confidence!] : ''));
  readonly badge = computed(() => {
    switch (this.advice().verdict) {
      case 'good': return { text: 'Conviene', cls: 'good' };
      case 'bad': return { text: 'Non conviene', cls: 'bad' };
      case 'neutral': return { text: 'Dipende', cls: 'warn' };
      default: return null;
    }
  });
}
