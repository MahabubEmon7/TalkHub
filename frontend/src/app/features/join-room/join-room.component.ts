import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { switchMap } from 'rxjs';
import { GuestSessionService } from '../../core/services/guest-session.service';
import { RoomApiService } from '../../core/services/room-api.service';

@Component({
  selector: 'app-join-room',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './join-room.component.html',
  styleUrl: './join-room.component.scss'
})
export class JoinRoomComponent implements OnInit {
  private readonly guestSession = inject(GuestSessionService);
  private readonly roomApi = inject(RoomApiService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  roomCode = '';
  nickname = this.guestSession.nickname();
  password = '';

  readonly submitting = signal(false);
  readonly error = signal<string | null>(null);

  ngOnInit(): void {
    const code = this.route.snapshot.queryParamMap.get('code');
    if (code) {
      this.roomCode = code.toUpperCase();
    }
  }

  submit(): void {
    this.error.set(null);
    const code = this.roomCode.trim().toUpperCase();
    if (!code || !this.nickname.trim()) {
      this.error.set('Room ID and Nickname are required.');
      return;
    }

    this.submitting.set(true);

    this.guestSession
      .createOrUpdateSession(this.nickname.trim())
      .pipe(switchMap(() => this.roomApi.joinRoom(code, this.password.trim() || undefined)))
      .subscribe({
        next: (room) => {
          this.submitting.set(false);
          void this.router.navigate(['/room', room.roomCode]);
        },
        error: (err) => {
          this.submitting.set(false);
          this.error.set(err?.error?.error?.message ?? err.message ?? 'Could not join room.');
        }
      });
  }
}
