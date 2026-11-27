import { Injectable, computed, inject, signal } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable, catchError, map, of, tap, throwError } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ApiResponse, GuestSessionContext, GuestSessionResponse } from '../models/api.models';

const STORAGE_KEY = 'talkhub_guest_session';

@Injectable({ providedIn: 'root' })
export class GuestSessionService {
  private readonly http = inject(HttpClient);
  private readonly _session = signal<GuestSessionResponse | null>(this.loadFromStorage());

  readonly session = this._session.asReadonly();
  readonly isAuthenticated = computed(() => {
    const current = this._session();
    if (!current) return false;
    return new Date(current.expiresAt).getTime() > Date.now();
  });
  readonly nickname = computed(() => this._session()?.nickname ?? '');
  readonly guestId = computed(() => this._session()?.guestId ?? '');

  getToken(): string | null {
    const current = this._session();
    if (!current) return null;
    if (new Date(current.expiresAt).getTime() <= Date.now()) {
      this.clearSession();
      return null;
    }
    return current.sessionToken;
  }

  createOrUpdateSession(nickname: string): Observable<GuestSessionResponse> {
    return this.http
      .post<ApiResponse<GuestSessionResponse>>(`${environment.apiBaseUrl}/guests/session`, { nickname })
      .pipe(
        map((res) => {
          if (!res.success || !res.data) {
            throw new Error(res.error?.message ?? 'Failed to create guest session');
          }
          return res.data;
        }),
        tap((session) => this.saveToStorage(session))
      );
  }

  validateSession(): Observable<boolean> {
    if (!this.getToken()) {
      return of(false);
    }

    return this.http
      .get<ApiResponse<GuestSessionContext>>(`${environment.apiBaseUrl}/guests/session`)
      .pipe(
        map((res) => res.success && !!res.data),
        catchError(() => {
          this.clearSession();
          return of(false);
        })
      );
  }

  clearSession(): void {
    this._session.set(null);
    try {
      localStorage.removeItem(STORAGE_KEY);
    } catch {
      // Ignore storage errors in restricted environments
    }
  }

  private saveToStorage(session: GuestSessionResponse): void {
    this._session.set(session);
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(session));
    } catch {
      // Ignore storage errors
    }
  }

  private loadFromStorage(): GuestSessionResponse | null {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      if (!raw) return null;
      const parsed = JSON.parse(raw) as GuestSessionResponse;
      if (new Date(parsed.expiresAt).getTime() <= Date.now()) {
        localStorage.removeItem(STORAGE_KEY);
        return null;
      }
      return parsed;
    } catch {
      return null;
    }
  }
}
