import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  ApiResponse,
  CreateRoomRequest,
  ParticipantResponse,
  RealtimeKitTokenResponse,
  RoomDetailResponse,
  RoomSummaryResponse
} from '../models/api.models';

@Injectable({ providedIn: 'root' })
export class RoomApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/rooms`;

  getPublicRooms(search?: string, excludeFull = false): Observable<RoomSummaryResponse[]> {
    let params = new HttpParams();
    if (search?.trim()) {
      params = params.set('search', search.trim());
    }
    if (excludeFull) {
      params = params.set('excludeFull', 'true');
    }

    return this.http
      .get<ApiResponse<RoomSummaryResponse[]>>(this.baseUrl, { params })
      .pipe(map((res) => this.unwrap(res)));
  }

  getRandomRoom(): Observable<RoomSummaryResponse> {
    return this.http
      .get<ApiResponse<RoomSummaryResponse>>(`${this.baseUrl}/random`)
      .pipe(map((res) => this.unwrap(res)));
  }

  getRoom(roomCode: string): Observable<RoomDetailResponse> {
    return this.http
      .get<ApiResponse<RoomDetailResponse>>(`${this.baseUrl}/${encodeURIComponent(roomCode)}`)
      .pipe(map((res) => this.unwrap(res)));
  }

  createRoom(request: CreateRoomRequest): Observable<RoomDetailResponse> {
    return this.http
      .post<ApiResponse<RoomDetailResponse>>(this.baseUrl, request)
      .pipe(map((res) => this.unwrap(res)));
  }

  joinRoom(roomCode: string, password?: string): Observable<RoomDetailResponse> {
    return this.http
      .post<ApiResponse<RoomDetailResponse>>(
        `${this.baseUrl}/${encodeURIComponent(roomCode)}/join`,
        password ? { password } : {}
      )
      .pipe(map((res) => this.unwrap(res)));
  }

  leaveRoom(roomCode: string): Observable<void> {
    return this.http
      .post<ApiResponse<unknown>>(`${this.baseUrl}/${encodeURIComponent(roomCode)}/leave`, {})
      .pipe(map(() => void 0));
  }

  closeRoom(roomCode: string): Observable<void> {
    return this.http
      .post<ApiResponse<unknown>>(`${this.baseUrl}/${encodeURIComponent(roomCode)}/close`, {})
      .pipe(map(() => void 0));
  }

  getParticipants(roomCode: string): Observable<ParticipantResponse[]> {
    return this.http
      .get<ApiResponse<ParticipantResponse[]>>(`${this.baseUrl}/${encodeURIComponent(roomCode)}/participants`)
      .pipe(map((res) => this.unwrap(res)));
  }

  issueToken(roomCode: string): Observable<RealtimeKitTokenResponse> {
    return this.http
      .post<ApiResponse<RealtimeKitTokenResponse>>(`${this.baseUrl}/${encodeURIComponent(roomCode)}/token`, {})
      .pipe(map((res) => this.unwrap(res)));
  }

  private unwrap<T>(res: ApiResponse<T>): T {
    if (!res.success || res.data === null || res.data === undefined) {
      throw new Error(res.error?.message ?? 'API request failed');
    }
    return res.data;
  }
}
