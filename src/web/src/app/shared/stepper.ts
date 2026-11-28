import { ChangeDetectionStrategy, Component, input, model } from '@angular/core';
import { Icon } from './icon';
import { num } from '../core/format';

/** Campo numerico con pulsanti − / + grandi, comodo da telefono. */
@Component({
  selector: 'app-stepper',
  imports: [Icon],
  template: `
    <div class="stepper">
      <div class="label">
        <span class="ico" [style.color]="color()"><app-icon [name]="icon()" [size]="20" /></span>
        <div>
          <div class="name">{{ label() }}</div>
          @if (hint()) { <div class="hint">{{ hint() }}</div> }
        </div>
      </div>
      <div class="controls">
        <button type="button" (click)="change(-step())" [disabled]="value() <= min()" [attr.aria-label]="'Diminuisci ' + label()">
          <app-icon name="minus" [size]="18" />
        </button>
        <output class="value num" [class.zero]="value() === 0">{{ display() }}<small>{{ unit() }}</small></output>
        <button type="button" (click)="change(step())" [disabled]="value() >= max()" [attr.aria-label]="'Aumenta ' + label()">
          <app-icon name="plus" [size]="18" />
        </button>
      </div>
    </div>
  `,
  styles: `
    .stepper { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 12px 0; }
    .label { display: flex; align-items: center; gap: 12px; min-width: 0; }
    .ico { width: 38px; height: 38px; border-radius: 12px; background: var(--surface-2); display: grid; place-items: center; flex: none; }
    .name { font-weight: 600; }
    .hint { font-size: 12px; color: var(--text-3); }
    .controls { display: flex; align-items: center; gap: 6px; flex: none; }
    button {
      appearance: none; width: 40px; height: 40px; border-radius: 12px; border: 1px solid var(--border);
      background: var(--surface); color: var(--text); display: grid; place-items: center; cursor: pointer;
      &:disabled { opacity: .35; cursor: default; }
      &:active:not(:disabled) { transform: scale(.95); }
    }
    .value { min-width: 56px; text-align: center; font-size: 20px; font-weight: 700; }
    .value.zero { color: var(--text-3); }
    small { font-size: 12px; font-weight: 500; margin-left: 2px; color: var(--text-3); }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Stepper {
  readonly value = model(0);
  readonly label = input.required<string>();
  readonly hint = input<string>('');
  readonly icon = input('plus');
  readonly color = input('var(--text-2)');
  readonly unit = input('');
  readonly step = input(1);
  readonly min = input(0);
  readonly max = input(24);
  readonly decimals = input(0);

  display(): string { return num(this.value(), this.decimals()); }

  change(delta: number): void {
    const v = Math.round((this.value() + delta) * 100) / 100;
    this.value.set(Math.min(this.max(), Math.max(this.min(), v)));
  }
}
