import { Component, OnDestroy, OnInit, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Subject, firstValueFrom, takeUntil } from 'rxjs';
import { ParticipantResponse, RoomDetailResponse } from '../../core/models/api.models';
import { GuestSessionService } from '../../core/services/guest-session.service';
import { RealtimeKitAudioService } from '../../core/services/realtimekit-audio.service';
import { RoomApiService } from '../../core/services/room-api.service';
import { SignalRService } from '../../core/services/signalr.service';

@Component({
  selector: 'app-voice-room',
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './voice-room.component.html',
  styleUrl: './voice-room.component.scss'
})
export class VoiceRoomComponent implements OnInit, OnDestroy {
  readonly roomCode = input.required<string>();

  protected readonly guestSession = inject(GuestSessionService);
  protected readonly audio = inject(RealtimeKitAudioService);
  protected readonly signalR = inject(SignalRService);
  private readonly roomApi = inject(RoomApiService);
  private readonly router = inject(Router);
  private readonly destroy$ = new Subject<void>();

  readonly room = signal<RoomDetailResponse | null>(null);
  readonly participants = signal<ParticipantResponse[]>([]);
  readonly loading = signal(true);
  readonly joining = signal(false);
  readonly joined = signal(false);
  readonly copied = signal(false);
  readonly error = signal<string | null>(null);
  readonly nowMs = signal(Date.now());
  private clockTimer: ReturnType<typeof setInterval> | null = null;

  nickname = this.guestSession.nickname();
  password = '';

  readonly activeSpeakersText = computed(() => {
    const speaking = this.audio.speakingGuestIds();
    const names = this.participants()
      .filter((p) => !p.isMuted && speaking.has(p.guestId))
      .map((p) => p.nickname);
    return names.join(', ');
  });

  readonly isHost = computed(() => {
    const r = this.room();
    const myId = this.guestSession.guestId();
    return !!r && !!myId && r.createdByGuestId === myId;
  });

  readonly shareUrl = computed(() => {
    if (typeof window === 'undefined') return '';
    return `${window.location.origin}/room/${this.roomCode().toUpperCase()}`;
  });

  ngOnInit(): void {
    this.registerSignalREvents();
    this.clockTimer = setInterval(() => this.nowMs.set(Date.now()), 1000);
    void this.loadRoomAndAutoConnect();
  }

  ngOnDestroy(): void {
    if (this.clockTimer) {
      clearInterval(this.clockTimer);
      this.clockTimer = null;
    }
    this.destroy$.next();
    this.destroy$.complete();
    void this.signalR.leaveRoomGroup(this.roomCode());
    void this.audio.leaveSession();
  }

  formatDuration(totalSeconds: number): string {
    const clamped = Math.max(0, Math.floor(totalSeconds));
    const hours = Math.floor(clamped / 3600);
    const minutes = Math.floor((clamped % 3600) / 60);
    const seconds = clamped % 60;
    const mm = String(minutes).padStart(2, '0');
    const ss = String(seconds).padStart(2, '0');
    return hours > 0 ? `${hours}:${mm}:${ss}` : `${mm}:${ss}`;
  }

  participantCallDuration(joinedAt: string): string {
    const joinedMs = Date.parse(joinedAt);
    if (Number.isNaN(joinedMs)) return '00:00';
    return this.formatDuration((this.nowMs() - joinedMs) / 1000);
  }

  async loadRoomAndAutoConnect(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);

    try {
      const detail = await firstValueFrom(this.roomApi.getRoom(this.roomCode()));
      this.room.set(detail);
      this.participants.set(detail.participants);

      const myGuestId = this.guestSession.guestId();
      const alreadyInRoom = !!myGuestId && detail.participants.some((p) => p.guestId === myGuestId);

      if (alreadyInRoom && detail.status !== 'Closed' && detail.status !== 'Expired') {
        await this.connectVoiceAndEvents(detail.roomCode);
      }
    } catch (err: any) {
      this.error.set(err?.error?.error?.message ?? err?.message ?? 'Failed to load room.');
    } finally {
      this.loading.set(false);
    }
  }

  async joinNow(): Promise<void> {
    this.error.set(null);
    if (!this.guestSession.isAuthenticated()) {
      if (!this.nickname.trim()) {
        this.error.set('Please enter a nickname to join.');
        return;
      }
    }

    this.joining.set(true);
    try {
      if (!this.guestSession.isAuthenticated() || (this.nickname.trim() && this.nickname.trim() !== this.guestSession.nickname())) {
        await firstValueFrom(this.guestSession.createOrUpdateSession(this.nickname.trim()));
      }

      const detail = await firstValueFrom(
        this.roomApi.joinRoom(this.roomCode(), this.password.trim() || undefined)
      );
      this.room.set(detail);
      this.participants.set(detail.participants);

      await this.connectVoiceAndEvents(detail.roomCode);
    } catch (err: any) {
      this.error.set(err?.error?.error?.message ?? err?.message ?? 'Could not join room.');
    } finally {
      this.joining.set(false);
    }
  }

  async retryMicPermission(): Promise<void> {
    const granted = await this.audio.requestMicrophonePermission();
    if (granted && this.room()) {
      await this.connectVoiceAndEvents(this.room()!.roomCode);
    }
  }

  async toggleMute(): Promise<void> {
    const muted = await this.audio.toggleMute();
    await this.signalR.setMuteState(this.roomCode(), muted);
    const myId = this.guestSession.guestId();
    this.participants.update((list) =>
      list.map((p) => (p.guestId === myId ? { ...p, isMuted: muted } : p))
    );
  }

  async leaveRoom(): Promise<void> {
    try {
      await this.signalR.leaveRoomGroup(this.roomCode());
      await this.audio.leaveSession();
      await firstValueFrom(this.roomApi.leaveRoom(this.roomCode()));
    } finally {
      void this.router.navigate(['/rooms']);
    }
  }

  async closeRoom(): Promise<void> {
    try {
      await firstValueFrom(this.roomApi.closeRoom(this.roomCode()));
      await this.audio.leaveSession();
      void this.router.navigate(['/rooms']);
    } catch (err: any) {
      this.error.set(err?.error?.error?.message ?? err?.message ?? 'Failed to close room.');
    }
  }

  copyShareLink(): void {
    if (typeof navigator === 'undefined') return;
    void navigator.clipboard.writeText(this.shareUrl()).then(() => {
      this.copied.set(true);
      setTimeout(() => this.copied.set(false), 2000);
    });
  }

  private async connectVoiceAndEvents(code: string): Promise<void> {
    await this.signalR.joinRoomGroup(code);
    this.joined.set(true);

    const hasMic = await this.audio.requestMicrophonePermission();
    if (!hasMic) {
      return;
    }

    const tokenRes = await firstValueFrom(this.roomApi.issueToken(code));
    await this.audio.joinVoiceSession(tokenRes.authToken);
  }

  private registerSignalREvents(): void {
    this.signalR.participantJoined$.pipe(takeUntil(this.destroy$)).subscribe((participant) => {
      this.participants.update((list) => {
        if (list.some((p) => p.guestId === participant.guestId)) return list;
        return [...list, participant];
      });
    });

    this.signalR.participantLeft$.pipe(takeUntil(this.destroy$)).subscribe(({ guestId }) => {
      this.participants.update((list) => list.filter((p) => p.guestId !== guestId));
    });

    this.signalR.participantMuted$.pipe(takeUntil(this.destroy$)).subscribe(({ guestId }) => {
      this.participants.update((list) =>
        list.map((p) => (p.guestId === guestId ? { ...p, isMuted: true } : p))
      );
    });

    this.signalR.participantUnmuted$.pipe(takeUntil(this.destroy$)).subscribe(({ guestId }) => {
      this.participants.update((list) =>
        list.map((p) => (p.guestId === guestId ? { ...p, isMuted: false } : p))
      );
    });

    this.signalR.roomUpdated$.pipe(takeUntil(this.destroy$)).subscribe((summary) => {
      this.room.update((current) =>
        current && current.roomCode === summary.roomCode
          ? { ...current, status: summary.status, activeParticipants: summary.activeParticipants }
          : current
      );
    });

    this.signalR.roomClosed$.pipe(takeUntil(this.destroy$)).subscribe(async ({ roomCode }) => {
      if (roomCode === this.roomCode().toUpperCase()) {
        await this.audio.leaveSession();
        this.room.update((current) => (current ? { ...current, status: 'Closed' } : current));
        this.error.set('This room was closed by the host.');
      }
    });
  }
}
