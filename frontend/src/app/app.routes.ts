import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: '',
    loadComponent: () => import('./features/home/home.component').then((m) => m.HomeComponent)
  },
  {
    path: 'rooms',
    loadComponent: () => import('./features/public-rooms/public-rooms.component').then((m) => m.PublicRoomsComponent)
  },
  {
    path: 'create',
    loadComponent: () => import('./features/create-room/create-room.component').then((m) => m.CreateRoomComponent)
  },
  {
    path: 'join',
    loadComponent: () => import('./features/join-room/join-room.component').then((m) => m.JoinRoomComponent)
  },
  {
    path: 'room/:roomCode',
    loadComponent: () => import('./features/voice-room/voice-room.component').then((m) => m.VoiceRoomComponent)
  },
  {
    path: 'admin',
    loadComponent: () => import('./features/admin/admin.component').then((m) => m.AdminComponent)
  },
  {
    path: '**',
    redirectTo: ''
  }
];
