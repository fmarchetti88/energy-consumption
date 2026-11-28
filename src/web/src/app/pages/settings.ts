import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api } from '../core/api';
import { AuthService, errorMessage } from '../core/auth';
import { Settings } from '../core/models';
import { Icon } from '../shared/icon';

interface FieldDef { key: keyof Settings; label: string; hint?: string; step?: number; unit?: string; }

@Component({
  selector: 'app-settings',
  imports: [FormsModule, Icon],
  template: `
    <div class="page narrow">
      <header class="page-header">
        <div>
          <h1>Impostazioni</h1>
          <p class="subtitle">Prezzi e parametri usati per calcoli e consigli</p>
        </div>
      </header>

      @if (s(); as st) {
        <form (ngSubmit)="save()" class="form">
          @for (g of groups; track g.title) {
            <section class="card">
              <div class="card-title">{{ g.title }}</div>
              @if (g.caption) { <p class="card-caption" style="margin: 4px 0 12px">{{ g.caption }}</p> }
              <div class="fields">
                @for (f of g.fields; track f.key) {
                  <div class="field">
                    <label [for]="f.key">{{ f.label }} @if (f.unit) { <span class="faint">({{ f.unit }})</span> }</label>
                    <input class="input num" type="number" [id]="f.key" [name]="f.key" [step]="f.step ?? 0.01"
                           [ngModel]="st[f.key]" (ngModelChange)="set(f.key, $event)" />
                    @if (f.hint) { <span class="hint">{{ f.hint }}</span> }
                  </div>
                }
              </div>
            </section>
          }

          <section class="card">
            <div class="card-title">Posizione (meteo)</div>
            <div class="fields" style="margin-top: 12px">
              <div class="field full">
                <label for="loc">Località</label>
                <input class="input" id="loc" name="loc" [ngModel]="st.locationName" (ngModelChange)="set('locationName', $event)" />
              </div>
              <div class="field">
                <label for="lat">Latitudine</label>
                <input class="input num" type="number" step="0.0001" id="lat" name="lat" [ngModel]="st.latitude" (ngModelChange)="set('latitude', $event)" />
              </div>
              <div class="field">
                <label for="lon">Longitudine</label>
                <input class="input num" type="number" step="0.0001" id="lon" name="lon" [ngModel]="st.longitude" (ngModelChange)="set('longitude', $event)" />
              </div>
            </div>
          </section>

          <section class="card">
            <div class="card-title">Modello</div>
            <div class="fields" style="margin-top: 12px">
              <div class="field">
                <label for="bt">Temperatura base gradi giorno (°C)</label>
                <input class="input num" type="number" step="0.5" id="bt" name="bt" placeholder="automatica"
                       [ngModel]="st.baseTemperature" (ngModelChange)="set('baseTemperature', $event === '' ? null : $event)" />
                <span class="hint">Lascia vuoto: viene scelta quella che spiega meglio i tuoi consumi.</span>
              </div>
            </div>
          </section>

          @if (message(); as m) { <div class="alert" [class.success]="m.ok" [class.error]="!m.ok">{{ m.text }}</div> }
          <button class="btn btn-primary btn-block" type="submit" [disabled]="saving()">{{ saving() ? 'Salvataggio…' : 'Salva impostazioni' }}</button>
        </form>
      }

      <section class="card">
        <div class="card-title">Account</div>
        <form class="fields" style="margin-top: 12px" (ngSubmit)="changePassword()">
          <div class="field">
            <label for="cp">Password attuale</label>
            <input class="input" type="password" id="cp" name="cp" autocomplete="current-password" [(ngModel)]="currentPassword" />
          </div>
          <div class="field">
            <label for="np">Nuova password</label>
            <input class="input" type="password" id="np" name="np" autocomplete="new-password" [(ngModel)]="newPassword" />
            <span class="hint">Almeno 8 caratteri</span>
          </div>
          @if (pwMessage(); as m) { <div class="alert full" [class.success]="m.ok" [class.error]="!m.ok">{{ m.text }}</div> }
          <div class="full actions">
            <button class="btn btn-ghost" type="submit" [disabled]="!currentPassword || newPassword.length < 8">Cambia password</button>
            <button class="btn btn-danger" type="button" (click)="auth.logout()"><app-icon name="logout" [size]="16" /> Esci</button>
          </div>
        </form>
      </section>
    </div>
  `,
  styles: `
    .narrow { max-width: 760px; }
    .form { display: flex; flex-direction: column; gap: 16px; }
    .fields { display: grid; grid-template-columns: 1fr; gap: 14px; }
    @media (min-width: 600px) { .fields { grid-template-columns: 1fr 1fr; } }
    .full { grid-column: 1 / -1; }
    .actions { display: flex; gap: 8px; flex-wrap: wrap; justify-content: space-between; }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SettingsPage {
  private readonly api = inject(Api);
  protected readonly auth = inject(AuthService);
  readonly s = signal<Settings | null>(null);
  readonly saving = signal(false);
  readonly message = signal<{ ok: boolean; text: string } | null>(null);
  readonly pwMessage = signal<{ ok: boolean; text: string } | null>(null);
  currentPassword = '';
  newPassword = '';

  readonly groups: { title: string; caption?: string; fields: FieldDef[] }[] = [
    {
      title: 'Prezzi',
      caption: 'Prendili dalle bollette: prezzo totale (materia prima + trasporto + oneri + IVA) diviso per i consumi.',
      fields: [
        { key: 'gasPricePerM3', label: 'Metano', unit: '€/m³' },
        { key: 'electricityPricePerKwh', label: 'Elettricità', unit: '€/kWh' },
        { key: 'woodPricePerKg', label: 'Legna', unit: '€/kg', hint: 'es. 18 €/quintale = 0,18 €/kg' },
        { key: 'woodKgPerHour', label: 'Legna bruciata per ora', unit: 'kg/h', step: 0.1 },
      ],
    },
    {
      title: 'Impianto',
      fields: [
        { key: 'gasUsefulKwhPerM3', label: 'Calore utile per m³ di metano', unit: 'kWh', step: 0.1, hint: 'Caldaia a condensazione: circa 9,7' },
        { key: 'splitScop', label: 'SCOP split (riscaldamento)', step: 0.1, hint: 'Dalla scheda tecnica Haier; circa 4' },
        { key: 'splitLivingKw', label: 'Assorbimento medio split sala', unit: 'kW', step: 0.05 },
        { key: 'splitStudyKw', label: 'Assorbimento medio split studio', unit: 'kW', step: 0.05 },
        { key: 'fireplaceEfficiency', label: 'Rendimento camino a inserto', step: 0.05, hint: 'Da 0 a 1 (es. 0,75)' },
        { key: 'woodKwhPerKg', label: 'Energia della legna', unit: 'kWh/kg', step: 0.1, hint: 'Legna stagionata: circa 4' },
      ],
    },
    {
      title: 'Casa e termostato',
      fields: [
        { key: 'houseAreaM2', label: 'Superficie', unit: 'm²', step: 1 },
        { key: 'defaultSetpointDay', label: 'Termostato giorno', unit: '°C', step: 0.5 },
        { key: 'defaultSetpointNight', label: 'Termostato notte', unit: '°C', step: 0.5 },
        { key: 'nightHours', label: 'Ore in fascia notte', unit: 'h', step: 1 },
      ],
    },
  ];

  constructor() {
    this.api.settings().subscribe(s => this.s.set(s));
  }

  set<K extends keyof Settings>(key: K, value: Settings[K]): void {
    const cur = this.s();
    if (cur) this.s.set({ ...cur, [key]: value });
  }

  save(): void {
    const cur = this.s();
    if (!cur) return;
    this.saving.set(true);
    this.message.set(null);
    this.api.saveSettings(cur).subscribe({
      next: s => { this.s.set(s); this.saving.set(false); this.message.set({ ok: true, text: 'Impostazioni salvate.' }); },
      error: e => { this.saving.set(false); this.message.set({ ok: false, text: errorMessage(e) }); },
    });
  }

  changePassword(): void {
    this.pwMessage.set(null);
    this.api.changePassword(this.currentPassword, this.newPassword).subscribe({
      next: () => {
        this.currentPassword = '';
        this.newPassword = '';
        this.pwMessage.set({ ok: true, text: 'Password aggiornata.' });
      },
      error: e => this.pwMessage.set({ ok: false, text: errorMessage(e) }),
    });
  }
}
