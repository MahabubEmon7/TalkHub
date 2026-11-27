import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Subject, takeUntil } from 'rxjs';
import { RoomSummaryResponse } from '../../core/models/api.models';
import { GuestSessionService } from '../../core/services/guest-session.service';
import { RoomApiService } from '../../core/services/room-api.service';
import { SignalRService } from '../../core/services/signalr.service';

@Component({
  selector: 'app-public-rooms',
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './public-rooms.component.html',
  styleUrl: './public-rooms.component.scss'
})
export class PublicRoomsComponent implements OnInit, OnDestroy {
  private readonly roomApi = inject(RoomApiService);
  private readonly guestSession = inject(GuestSessionService);
  private readonly signalR = inject(SignalRService);
  private readonly router = inject(Router);
  private readonly destroy$ = new Subject<void>();
  private pollTimer: ReturnType<typeof setInterval> | null = null;

  search = '';
  excludeFull = false;

  readonly rooms = signal<RoomSummaryResponse[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  ngOnInit(): void {
    this.loadRooms();
    void this.signalR.subscribeLobby();

    this.pollTimer = setInterval(() => {
      if (!this.guestSession.isAuthenticated() || this.signalR.connectionState() !== 'connected') {
        this.loadRooms(true);
      }
    }, 5000);

    this.signalR.reconnected$.pipe(takeUntil(this.destroy$)).subscribe(() => {
      this.loadRooms(true);
    });

    this.signalR.roomCreated$.pipe(takeUntil(this.destroy$)).subscribe((room) => {
      this.rooms.update((list) => [room, ...list.filter((r) => r.roomCode !== room.roomCode)]);
    });

    this.signalR.roomUpdated$.pipe(takeUntil(this.destroy$)).subscribe((updated) => {
      this.rooms.update((list) => {
        const exists = list.some((r) => r.roomCode === updated.roomCode);
        return exists
          ? list.map((r) => (r.roomCode === updated.roomCode ? updated : r))
          : [updated, ...list];
      });
    });

    this.signalR.roomClosed$.pipe(takeUntil(this.destroy$)).subscribe(({ roomCode }) => {
      this.rooms.update((list) => list.filter((r) => r.roomCode !== roomCode));
    });
  }

  ngOnDestroy(): void {
    if (this.pollTimer) {
      clearInterval(this.pollTimer);
      this.pollTimer = null;
    }
    this.destroy$.next();
    this.destroy$.complete();
    void this.signalR.unsubscribeLobby();
  }

  loadRooms(silent = false): void {
    if (!silent) {
      this.loading.set(true);
      this.error.set(null);
    }
    this.roomApi.getPublicRooms(this.search, this.excludeFull).subscribe({
      next: (list) => {
        this.rooms.set(list);
        if (!silent) {
          this.loading.set(false);
        }
      },
      error: (err) => {
        if (!silent) {
          this.error.set(err?.error?.error?.message ?? err.message ?? 'Failed to load rooms.');
          this.loading.set(false);
        }
      }
    });
  }

  joinRandom(): void {
    this.error.set(null);
    this.roomApi.getRandomRoom().subscribe({
      next: (room) => void this.router.navigate(['/room', room.roomCode]),
      error: (err) => this.error.set(err?.error?.error?.message ?? 'No available public rooms right now.')
    });
  }
}
