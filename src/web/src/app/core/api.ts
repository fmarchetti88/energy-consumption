import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  Analysis, Consumption, DailyLog, Dashboard, EntryResponse, Granularity, LoginResponse, Reading, Settings,
} from './models';

export interface EntryRequest {
  date: string;
  readAt: string | null;
  value: number | null;
  showers: number;
  fireplaceHours: number;
  splitLivingHours: number;
  splitStudyHours: number;
  setpointDay: number | null;
  setpointNight: number | null;
  note: string | null;
}

@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);

  login(username: string, password: string): Observable<LoginResponse> {
    return this.http.post<LoginResponse>('/api/auth/login', { username, password });
  }
  changePassword(currentPassword: string, newPassword: string): Observable<void> {
    return this.http.put<void>('/api/auth/password', { currentPassword, newPassword });
  }

  dashboard(): Observable<Dashboard> { return this.http.get<Dashboard>('/api/dashboard'); }
  analysis(): Observable<Analysis> { return this.http.get<Analysis>('/api/analysis'); }
  consumption(granularity: Granularity, from?: string, to?: string): Observable<Consumption> {
    const params: Record<string, string> = { granularity };
    if (from) params['from'] = from;
    if (to) params['to'] = to;
    return this.http.get<Consumption>('/api/consumption', { params });
  }

  entry(req: EntryRequest): Observable<EntryResponse> { return this.http.post<EntryResponse>('/api/entries', req); }

  readings(): Observable<Reading[]> { return this.http.get<Reading[]>('/api/readings'); }
  updateReading(id: number, readAt: string, value: number, note: string | null): Observable<Reading> {
    return this.http.put<Reading>(`/api/readings/${id}`, { readAt, value, note });
  }
  deleteReading(id: number): Observable<void> { return this.http.delete<void>(`/api/readings/${id}`); }

  logs(): Observable<DailyLog[]> { return this.http.get<DailyLog[]>('/api/daily-logs'); }
  log(date: string): Observable<DailyLog | null> { return this.http.get<DailyLog | null>(`/api/daily-logs/${date}`); }
  saveLog(log: DailyLog): Observable<DailyLog> {
    const { date, ...body } = log;
    return this.http.put<DailyLog>(`/api/daily-logs/${date}`, body);
  }
  deleteLog(date: string): Observable<void> { return this.http.delete<void>(`/api/daily-logs/${date}`); }

  settings(): Observable<Settings> { return this.http.get<Settings>('/api/settings'); }
  saveSettings(s: Settings): Observable<Settings> { return this.http.put<Settings>('/api/settings', s); }
}
