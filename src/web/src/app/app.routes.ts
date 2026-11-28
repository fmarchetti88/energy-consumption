import { Routes } from '@angular/router';
import { authGuard } from './core/auth';
import { Shell } from './shell';

export const routes: Routes = [
  { path: 'login', loadComponent: () => import('./pages/login').then(m => m.LoginPage), title: 'Accedi · Consumi' },
  {
    path: '',
    component: Shell,
    canActivate: [authGuard],
    children: [
      { path: '', loadComponent: () => import('./pages/dashboard').then(m => m.DashboardPage), title: 'Oggi · Consumi' },
      { path: 'inserisci', loadComponent: () => import('./pages/entry').then(m => m.EntryPage), title: 'Inserisci · Consumi' },
      { path: 'consumi', loadComponent: () => import('./pages/consumption').then(m => m.ConsumptionPage), title: 'Consumi' },
      { path: 'analisi', loadComponent: () => import('./pages/analysis').then(m => m.AnalysisPage), title: 'Analisi · Consumi' },
      { path: 'storico', loadComponent: () => import('./pages/history').then(m => m.HistoryPage), title: 'Storico · Consumi' },
      { path: 'impostazioni', loadComponent: () => import('./pages/settings').then(m => m.SettingsPage), title: 'Impostazioni · Consumi' },
    ],
  },
  { path: '**', redirectTo: '' },
];
