import { Injectable, inject, signal } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import { Subject } from 'rxjs';
import { environment } from '../../../environments/environment';
import { ParticipantResponse, RoomSummaryResponse } from '../models/api.models';
import { GuestSessionService } from './guest-session.service';

export type SignalRConnectionState = 'disconnected' | 'connecting' | 'connected' | 'reconnecting';

@Injectable({ providedIn: 'root' })
export class SignalRService {
  private readonly guestSession = inject(GuestSessionService);
  private connection: signalR.HubConnection | null = null;

  readonly connectionState = signal<SignalRConnectionState>('disconnected');

  readonly roomCreated$ = new Subject<RoomSummaryResponse>();
  readonly roomUpdated$ = new Subject<RoomSummaryResponse>();
  readonly roomClosed$ = new Subject<{ roomCode: string }>();
  readonly participantJoined$ = new Subject<ParticipantResponse>();
  readonly participantLeft$ = new Subject<{ guestId: string }>();
  readonly participantMuted$ = new Subject<{ guestId: string }>();
  readonly participantUnmuted$ = new Subject<{ guestId: string }>();

  async ensureConnected(): Promise<void> {
    if (this.connection?.state === signalR.HubConnectionState.Connected) {
      return;
    }

    if (!this.connection) {
      this.connection = new signalR.HubConnectionBuilder()
        .withUrl(environment.hubUrl, {
          accessTokenFactory: () => this.guestSession.getToken() ?? ''
        })
        .withAutomaticReconnect([0, 2000, 5000, 10000])
        .configureLogging(signalR.LogLevel.Warning)
        .build();

      this.registerHandlers(this.connection);
    }

    if (this.connection.state === signalR.HubConnectionState.Disconnected) {
      this.connectionState.set('connecting');
      await this.connection.start();
      this.connectionState.set('connected');
    }
  }

  async subscribeLobby(): Promise<void> {
    if (!this.guestSession.isAuthenticated()) return;
    await this.ensureConnected();
    await this.connection?.invoke('SubscribeLobby');
  }

  async unsubscribeLobby(): Promise<void> {
    if (this.connection?.state === signalR.HubConnectionState.Connected) {
      await this.connection.invoke('UnsubscribeLobby');
    }
  }

  async joinRoomGroup(roomCode: string): Promise<void> {
    await this.ensureConnected();
    await this.connection?.invoke('JoinRoomGroup', roomCode);
  }

  async leaveRoomGroup(roomCode: string): Promise<void> {
    if (this.connection?.state === signalR.HubConnectionState.Connected) {
      await this.connection.invoke('LeaveRoomGroup', roomCode);
    }
  }

  async setMuteState(roomCode: string, isMuted: boolean): Promise<void> {
    if (this.connection?.state === signalR.HubConnectionState.Connected) {
      await this.connection.invoke('SetMuteState', roomCode, isMuted);
    }
  }

  async disconnect(): Promise<void> {
    if (this.connection) {
      await this.connection.stop();
      this.connectionState.set('disconnected');
    }
  }

  private registerHandlers(conn: signalR.HubConnection): void {
    conn.onreconnecting(() => this.connectionState.set('reconnecting'));
    conn.onreconnected(() => this.connectionState.set('connected'));
    conn.onclose(() => this.connectionState.set('disconnected'));

    conn.on('RoomCreated', (room: RoomSummaryResponse) => this.roomCreated$.next(room));
    conn.on('RoomUpdated', (room: RoomSummaryResponse) => this.roomUpdated$.next(room));
    conn.on('RoomClosed', (payload: { roomCode: string }) => this.roomClosed$.next(payload));
    conn.on('ParticipantJoined', (participant: ParticipantResponse) => this.participantJoined$.next(participant));
    conn.on('ParticipantLeft', (payload: { guestId: string }) => this.participantLeft$.next(payload));
    conn.on('ParticipantMuted', (payload: { guestId: string }) => this.participantMuted$.next(payload));
    conn.on('ParticipantUnmuted', (payload: { guestId: string }) => this.participantUnmuted$.next(payload));
  }
}
