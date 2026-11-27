import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Subject, takeUntil } from 'rxjs';
import { RoomSummaryResponse } from '../../core/models/api.models';
import { GuestSessionService } from '../../core/services/guest-session.service';
import { RoomApiService } from '../../core/services/room-api.service';
import { SignalRService } from '../../core/services/signalr.service';

@Component({
  selector: 'app-home',
  standalone: true,
  imports: [RouterLink, FormsModule],
  templateUrl: './home.component.html',
  styleUrl: './home.component.scss'
})
export class HomeComponent implements OnInit, OnDestroy {
  private readonly roomApi = inject(RoomApiService);
  private readonly guestSession = inject(GuestSessionService);
  private readonly signalR = inject(SignalRService);
  private readonly router = inject(Router);
  private readonly destroy$ = new Subject<void>();

  readonly rooms = signal<RoomSummaryResponse[]>([]);
  readonly loadingRooms = signal<boolean>(true);
  readonly randomLoading = signal<boolean>(false);
  readonly error = signal<string | null>(null);
  nicknameInput = this.guestSession.nickname();

  ngOnInit(): void {
    this.loadRooms();
    this.setupLobbyLiveUpdates();
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
    void this.signalR.unsubscribeLobby();
  }

  loadRooms(): void {
    this.loadingRooms.set(true);
    this.roomApi.getPublicRooms(undefined, false).subscribe({
      next: (list) => {
        this.rooms.set(list.slice(0, 6));
        this.loadingRooms.set(false);
      },
      error: (err) => {
        this.error.set(err?.error?.error?.message ?? err.message ?? 'Could not load active rooms.');
        this.loadingRooms.set(false);
      }
    });
  }

  saveNickname(): void {
    if (!this.nicknameInput.trim()) return;
    this.error.set(null);
    this.guestSession.createOrUpdateSession(this.nicknameInput.trim()).subscribe({
      next: () => void this.signalR.subscribeLobby(),
      error: (err) => this.error.set(err?.error?.error?.message ?? err.message ?? 'Invalid nickname.')
    });
  }

  joinRandomRoom(): void {
    this.error.set(null);
    if (!this.guestSession.isAuthenticated()) {
      if (!this.nicknameInput.trim()) {
        this.error.set('Please enter a nickname first to jump into a random voice room.');
        return;
      }
      this.randomLoading.set(true);
      this.guestSession.createOrUpdateSession(this.nicknameInput.trim()).subscribe({
        next: () => this.fetchAndNavigateRandom(),
        error: (err) => {
          this.randomLoading.set(false);
          this.error.set(err?.error?.error?.message ?? err.message ?? 'Failed to start guest session.');
        }
      });
      return;
    }

    this.randomLoading.set(true);
    this.fetchAndNavigateRandom();
  }

  private fetchAndNavigateRandom(): void {
    this.roomApi.getRandomRoom().subscribe({
      next: (room) => {
        this.randomLoading.set(false);
        void this.router.navigate(['/room', room.roomCode]);
      },
      error: (err) => {
        this.randomLoading.set(false);
        this.error.set(err?.error?.error?.message ?? 'No available public rooms right now. Try creating one!');
      }
    });
  }

  private setupLobbyLiveUpdates(): void {
    void this.signalR.subscribeLobby();

    this.signalR.roomCreated$.pipe(takeUntil(this.destroy$)).subscribe((room) => {
      this.rooms.update((list) => [room, ...list.filter((r) => r.roomCode !== room.roomCode)].slice(0, 6));
    });

    this.signalR.roomUpdated$.pipe(takeUntil(this.destroy$)).subscribe((updated) => {
      this.rooms.update((list) => list.map((r) => (r.roomCode === updated.roomCode ? updated : r)));
    });

    this.signalR.roomClosed$.pipe(takeUntil(this.destroy$)).subscribe(({ roomCode }) => {
      this.rooms.update((list) => list.filter((r) => r.roomCode !== roomCode));
    });
  }
}
