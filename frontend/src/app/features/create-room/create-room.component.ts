import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { switchMap } from 'rxjs';
import { GuestSessionService } from '../../core/services/guest-session.service';
import { RoomApiService } from '../../core/services/room-api.service';

@Component({
  selector: 'app-create-room',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './create-room.component.html',
  styleUrl: './create-room.component.scss'
})
export class CreateRoomComponent {
  private readonly guestSession = inject(GuestSessionService);
  private readonly roomApi = inject(RoomApiService);
  private readonly router = inject(Router);

  nickname = this.guestSession.nickname();
  name = '';
  description = '';
  maxParticipants = 10;
  roomType: 1 | 2 = 1; // 1 = Public, 2 = Private
  password = '';
  durationMinutes = 180;

  readonly submitting = signal(false);
  readonly error = signal<string | null>(null);

  submit(): void {
    this.error.set(null);
    if (!this.nickname.trim() || !this.name.trim()) {
      this.error.set('Nickname and Room Name are required.');
      return;
    }

    this.submitting.set(true);

    this.guestSession
      .createOrUpdateSession(this.nickname.trim())
      .pipe(
        switchMap(() =>
          this.roomApi.createRoom({
            name: this.name.trim(),
            description: this.description.trim() || undefined,
            maxParticipants: Number(this.maxParticipants),
            roomType: Number(this.roomType) as 1 | 2,
            password: this.password.trim() || undefined,
            durationMinutes: Number(this.durationMinutes)
          })
        )
      )
      .subscribe({
        next: (room) => {
          this.submitting.set(false);
          void this.router.navigate(['/room', room.roomCode]);
        },
        error: (err) => {
          this.submitting.set(false);
          this.error.set(err?.error?.error?.message ?? err.message ?? 'Could not create room.');
        }
      });
  }
}
