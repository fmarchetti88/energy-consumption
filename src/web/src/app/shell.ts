import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth';
import { Icon } from './shared/icon';

interface NavItem { path: string; label: string; icon: string; exact?: boolean; }

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Icon],
  template: `
    <div class="layout">
      <aside class="sidebar">
        <div class="brand">
          <span class="logo"><app-icon name="flame" [size]="18" /></span>
          <div>
            <div class="brand-name">Casa</div>
            <div class="brand-sub">Consumi energetici</div>
          </div>
        </div>
        <a class="btn btn-accent new" routerLink="/inserisci"><app-icon name="plus" [size]="18" /> Inserisci lettura</a>
        <nav>
          @for (item of nav; track item.path) {
            <a [routerLink]="item.path" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: !!item.exact }">
              <app-icon [name]="item.icon" [size]="19" /> {{ item.label }}
            </a>
          }
        </nav>
        <div class="spacer"></div>
        <button class="logout" type="button" (click)="auth.logout()">
          <app-icon name="logout" [size]="18" /> Esci <span class="faint">· {{ auth.username() }}</span>
        </button>
      </aside>

      <main class="content"><router-outlet /></main>

      <nav class="tabbar" aria-label="Navigazione principale">
        @for (item of mobileNav; track item.path) {
          @if (item.path === '/inserisci') {
            <a class="fab" routerLink="/inserisci" aria-label="Inserisci lettura"><app-icon name="plus" [size]="26" /></a>
          } @else {
            <a [routerLink]="item.path" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: !!item.exact }">
              <app-icon [name]="item.icon" [size]="22" />
              <span>{{ item.label }}</span>
            </a>
          }
        }
      </nav>
    </div>
  `,
  styles: `
    .layout { min-height: 100dvh; }
    .sidebar { display: none; }
    .content { min-width: 0; }

    .tabbar {
      position: fixed; left: 0; right: 0; bottom: 0; z-index: 20;
      height: calc(var(--nav-h) + var(--safe-bottom)); padding-bottom: var(--safe-bottom);
      display: grid; grid-template-columns: repeat(5, 1fr); align-items: center;
      background: color-mix(in srgb, var(--surface) 88%, transparent);
      backdrop-filter: saturate(1.6) blur(16px); -webkit-backdrop-filter: saturate(1.6) blur(16px);
      border-top: 1px solid var(--border);
      a {
        display: flex; flex-direction: column; align-items: center; gap: 3px; text-decoration: none;
        color: var(--text-3); font-size: 11px; font-weight: 600; padding: 6px 0;
        &.active { color: var(--text); }
      }
      .fab {
        justify-self: center; width: 54px; height: 54px; border-radius: 18px; padding: 0;
        background: var(--gas); color: #fff; display: grid; place-items: center;
        box-shadow: 0 6px 18px color-mix(in srgb, var(--gas) 40%, transparent);
        transform: translateY(-10px);
      }
    }

    @media (min-width: 960px) {
      .layout { display: grid; grid-template-columns: 248px minmax(0, 1fr); }
      .tabbar { display: none; }
      .sidebar {
        display: flex; flex-direction: column; gap: 20px; position: sticky; top: 0; height: 100dvh;
        padding: 24px 16px; border-right: 1px solid var(--border); background: var(--surface);
      }
      .brand { display: flex; align-items: center; gap: 12px; padding: 0 8px; }
      .logo { width: 36px; height: 36px; border-radius: 11px; background: var(--gas); color: #fff; display: grid; place-items: center; }
      .brand-name { font-weight: 700; letter-spacing: -0.01em; }
      .brand-sub { font-size: 12px; color: var(--text-3); }
      .new { width: 100%; }
      nav { display: flex; flex-direction: column; gap: 2px; }
      nav a {
        display: flex; align-items: center; gap: 12px; padding: 10px 12px; border-radius: 10px;
        color: var(--text-2); text-decoration: none; font-weight: 500;
        &:hover { background: var(--surface-2); color: var(--text); }
        &.active { background: var(--surface-2); color: var(--text); font-weight: 600; }
      }
      .spacer { flex: 1; }
      .logout {
        appearance: none; border: 0; background: none; color: var(--text-2); font: inherit; font-size: 14px;
        display: flex; align-items: center; gap: 10px; padding: 10px 12px; border-radius: 10px; cursor: pointer;
        &:hover { background: var(--surface-2); }
      }
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Shell {
  protected readonly auth = inject(AuthService);

  protected readonly nav: NavItem[] = [
    { path: '/', label: 'Oggi', icon: 'home', exact: true },
    { path: '/consumi', label: 'Consumi', icon: 'chart' },
    { path: '/analisi', label: 'Analisi', icon: 'insight' },
    { path: '/storico', label: 'Storico', icon: 'list' },
    { path: '/impostazioni', label: 'Impostazioni', icon: 'settings' },
  ];

  protected readonly mobileNav: NavItem[] = [
    { path: '/', label: 'Oggi', icon: 'home', exact: true },
    { path: '/consumi', label: 'Consumi', icon: 'chart' },
    { path: '/inserisci', label: '', icon: 'plus' },
    { path: '/analisi', label: 'Analisi', icon: 'insight' },
    { path: '/storico', label: 'Altro', icon: 'list' },
  ];
}
