import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { RoomSummaryResponse } from '../../core/models/api.models';
import { AdminApiService } from '../../core/services/admin-api.service';

const ADMIN_TOKEN_STORAGE = 'talkhub_admin_token';
const ADMIN_USER_STORAGE = 'talkhub_admin_user';

@Component({
  selector: 'app-admin',
  standalone: true,
  imports: [FormsModule, RouterLink, DatePipe],
  templateUrl: './admin.component.html',
  styleUrl: './admin.component.scss'
})
export class AdminComponent implements OnInit {
  private readonly adminApi = inject(AdminApiService);

  readonly unlocked = signal(false);
  readonly showSettings = signal(false);
  readonly savingCredentials = signal(false);
  readonly adminUsername = signal('');
  readonly loading = signal(false);
  readonly deletingCode = signal<string | null>(null);
  readonly confirmDeleteCode = signal<string | null>(null);
  readonly rooms = signal<RoomSummaryResponse[]>([]);
  readonly error = signal<string | null>(null);
  readonly notice = signal<string | null>(null);

  private token = '';
  username = '';
  password = '';
  searchTerm = '';

  currentPassword = '';
  newUsername = '';
  newPassword = '';
  confirmNewPassword = '';

  readonly activeCount = computed(
    () => this.rooms().filter((r) => r.status === 'Active' || r.status === 'Full').length
  );

  readonly totalParticipants = computed(
    () => this.rooms().reduce((sum, r) => sum + r.activeParticipants, 0)
  );

  ngOnInit(): void {
    if (typeof sessionStorage !== 'undefined') {
      const savedToken = sessionStorage.getItem(ADMIN_TOKEN_STORAGE);
      const savedUser = sessionStorage.getItem(ADMIN_USER_STORAGE);
      if (savedToken) {
        this.token = savedToken;
        this.adminUsername.set(savedUser ?? 'Admin');
        void this.loadRoomsFromSession();
      }
    }
  }

  async login(): Promise<void> {
    const user = this.username.trim();
    if (!user || !this.password) {
      this.error.set('Please enter both username and password.');
      return;
    }

    this.loading.set(true);
    this.error.set(null);
    this.notice.set(null);

    try {
      const auth = await firstValueFrom(this.adminApi.login(user, this.password));
      this.token = auth.token;
      this.adminUsername.set(auth.username);
      this.password = '';

      if (typeof sessionStorage !== 'undefined') {
        sessionStorage.setItem(ADMIN_TOKEN_STORAGE, auth.token);
        sessionStorage.setItem(ADMIN_USER_STORAGE, auth.username);
      }

      const list = await firstValueFrom(this.adminApi.getAllRooms(this.token, this.searchTerm));
      this.rooms.set(list);
      this.unlocked.set(true);
    } catch (err: any) {
      this.unlocked.set(false);
      this.token = '';
      this.error.set(err?.error?.error?.message ?? err?.message ?? 'Invalid username or password.');
    } finally {
      this.loading.set(false);
    }
  }

  private async loadRoomsFromSession(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      const list = await firstValueFrom(this.adminApi.getAllRooms(this.token, this.searchTerm));
      this.rooms.set(list);
      this.unlocked.set(true);
    } catch {
      this.logout();
    } finally {
      this.loading.set(false);
    }
  }

  async refreshRooms(): Promise<void> {
    if (!this.unlocked() || !this.token) return;
    this.loading.set(true);
    this.error.set(null);

    try {
      const list = await firstValueFrom(this.adminApi.getAllRooms(this.token, this.searchTerm));
      this.rooms.set(list);
    } catch (err: any) {
      if (err?.status === 401) {
        this.logout();
        this.error.set('Session expired. Please log in again.');
      } else {
        this.error.set(err?.error?.error?.message ?? err?.message ?? 'Failed to load rooms.');
      }
    } finally {
      this.loading.set(false);
    }
  }

  requestDelete(roomCode: string): void {
    this.confirmDeleteCode.set(roomCode);
  }

  cancelDelete(): void {
    this.confirmDeleteCode.set(null);
  }

  async confirmDelete(room: RoomSummaryResponse): Promise<void> {
    this.deletingCode.set(room.roomCode);
    this.error.set(null);
    this.notice.set(null);

    try {
      await firstValueFrom(this.adminApi.deleteRoom(this.token, room.roomCode));
      this.rooms.update((list) => list.filter((r) => r.roomCode !== room.roomCode));
      this.confirmDeleteCode.set(null);
      this.notice.set(`Deleted room "${room.name}" (#${room.roomCode}).`);
    } catch (err: any) {
      this.error.set(err?.error?.error?.message ?? err?.message ?? 'Failed to delete room.');
    } finally {
      this.deletingCode.set(null);
    }
  }

  logout(): void {
    this.unlocked.set(false);
    this.showSettings.set(false);
    this.token = '';
    this.password = '';
    this.currentPassword = '';
    this.newUsername = '';
    this.newPassword = '';
    this.confirmNewPassword = '';
    this.adminUsername.set('');
    this.rooms.set([]);
    this.confirmDeleteCode.set(null);
    this.notice.set(null);
    this.error.set(null);
    if (typeof sessionStorage !== 'undefined') {
      sessionStorage.removeItem(ADMIN_TOKEN_STORAGE);
      sessionStorage.removeItem(ADMIN_USER_STORAGE);
    }
  }

  toggleSettings(): void {
    const next = !this.showSettings();
    this.showSettings.set(next);
    if (next) {
      this.newUsername = this.adminUsername();
      this.currentPassword = '';
      this.newPassword = '';
      this.confirmNewPassword = '';
      this.error.set(null);
    }
  }

  async saveCredentials(): Promise<void> {
    this.error.set(null);
    this.notice.set(null);

    if (!this.currentPassword || !this.newUsername.trim() || !this.newPassword) {
      this.error.set('Please fill in current password, new username, and new password.');
      return;
    }

    if (this.newPassword.length < 6) {
      this.error.set('New password must be at least 6 characters.');
      return;
    }

    if (this.newPassword !== this.confirmNewPassword) {
      this.error.set('New password and confirmation do not match.');
      return;
    }

    this.savingCredentials.set(true);
    try {
      const updated = await firstValueFrom(
        this.adminApi.updateCredentials(
          this.token,
          this.currentPassword,
          this.newUsername.trim(),
          this.newPassword
        )
      );
      this.token = updated.token;
      this.adminUsername.set(updated.username);
      if (typeof sessionStorage !== 'undefined') {
        sessionStorage.setItem(ADMIN_TOKEN_STORAGE, updated.token);
        sessionStorage.setItem(ADMIN_USER_STORAGE, updated.username);
      }

      this.currentPassword = '';
      this.newPassword = '';
      this.confirmNewPassword = '';
      this.showSettings.set(false);
      this.notice.set(`Admin credentials updated for "${updated.username}".`);
    } catch (err: any) {
      this.error.set(err?.error?.error?.message ?? err?.message ?? 'Failed to update admin credentials.');
    } finally {
      this.savingCredentials.set(false);
    }
  }
}
