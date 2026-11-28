import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { Api } from '../core/api';
import { AuthService, errorMessage } from '../core/auth';
import { Icon } from '../shared/icon';

@Component({
  selector: 'app-login',
  imports: [FormsModule, Icon],
  template: `
    <div class="wrap">
      <form class="card box" (ngSubmit)="submit()">
        <span class="logo"><app-icon name="flame" [size]="24" /></span>
        <h1>Bentornato</h1>
        <p class="muted">Accedi per vedere i consumi di casa.</p>

        <div class="field">
          <label for="u">Utente</label>
          <input id="u" class="input" name="username" autocomplete="username" [(ngModel)]="username" required />
        </div>
        <div class="field">
          <label for="p">Password</label>
          <input id="p" class="input" type="password" name="password" autocomplete="current-password" [(ngModel)]="password" required />
        </div>

        @if (error()) { <div class="alert error">{{ error() }}</div> }

        <button class="btn btn-primary btn-block" type="submit" [disabled]="loading() || !username || !password">
          {{ loading() ? 'Accesso in corso…' : 'Accedi' }}
        </button>
      </form>
    </div>
  `,
  styles: `
    .wrap { min-height: 100dvh; display: grid; place-items: center; padding: 16px; }
    .box { width: 100%; max-width: 380px; display: flex; flex-direction: column; gap: 16px; padding: 28px; }
    .logo { width: 48px; height: 48px; border-radius: 14px; background: var(--gas); color: #fff; display: grid; place-items: center; }
    h1 { margin-top: 4px; }
    p { margin-top: -10px; }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoginPage {
  private readonly api = inject(Api);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  username = '';
  password = '';
  readonly loading = signal(false);
  readonly error = signal('');

  submit(): void {
    this.loading.set(true);
    this.error.set('');
    this.api.login(this.username, this.password).subscribe({
      next: r => {
        this.auth.setSession(r);
        this.router.navigateByUrl('/');
      },
      error: e => {
        this.error.set(errorMessage(e));
        this.loading.set(false);
      },
    });
  }
}
