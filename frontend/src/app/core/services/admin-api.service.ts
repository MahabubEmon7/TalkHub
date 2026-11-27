import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ApiResponse, RoomSummaryResponse } from '../models/api.models';

export interface AdminLoginResponse {
  token: string;
  username: string;
  expiresAt: string;
}

@Injectable({ providedIn: 'root' })
export class AdminApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/admin`;

  login(username: string, password: string): Observable<AdminLoginResponse> {
    return this.http
      .post<ApiResponse<AdminLoginResponse>>(`${this.baseUrl}/login`, { username, password })
      .pipe(map((res) => this.unwrap(res)));
  }

  updateCredentials(
    token: string,
    currentPassword: string,
    newUsername: string,
    newPassword: string
  ): Observable<AdminLoginResponse> {
    return this.http
      .put<ApiResponse<AdminLoginResponse>>(
        `${this.baseUrl}/credentials`,
        { currentPassword, newUsername, newPassword },
        { headers: this.headers(token) }
      )
      .pipe(map((res) => this.unwrap(res)));
  }

  getAllRooms(token: string, search?: string): Observable<RoomSummaryResponse[]> {
    let params = new HttpParams();
    if (search?.trim()) {
      params = params.set('search', search.trim());
    }

    return this.http
      .get<ApiResponse<RoomSummaryResponse[]>>(`${this.baseUrl}/rooms`, {
        params,
        headers: this.headers(token)
      })
      .pipe(map((res) => this.unwrap(res)));
  }

  deleteRoom(token: string, roomCode: string): Observable<void> {
    return this.http
      .delete<ApiResponse<unknown>>(`${this.baseUrl}/rooms/${encodeURIComponent(roomCode)}`, {
        headers: this.headers(token)
      })
      .pipe(map(() => void 0));
  }

  private headers(token: string): HttpHeaders {
    return new HttpHeaders({ 'X-Admin-Token': token });
  }

  private unwrap<T>(res: ApiResponse<T>): T {
    if (!res.success || res.data === null || res.data === undefined) {
      throw new Error(res.error?.message ?? 'Admin request failed');
    }
    return res.data;
  }
}
