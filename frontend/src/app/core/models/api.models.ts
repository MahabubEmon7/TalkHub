export interface ApiError {
  code: string;
  message: string;
}

export interface ApiResponse<T> {
  success: boolean;
  data: T | null;
  error: ApiError | null;
}

export interface GuestSessionResponse {
  guestId: string;
  nickname: string;
  sessionToken: string;
  expiresAt: string;
}

export interface GuestSessionContext {
  guestUserId: string;
  guestId: string;
  nickname: string;
}

export type RoomType = 'Public' | 'Private';
export type RoomStatus = 'Active' | 'Full' | 'Closed' | 'Expired';

export interface ParticipantResponse {
  guestId: string;
  nickname: string;
  isMuted: boolean;
  connectionStatus: string;
  joinedAt: string;
  isHost: boolean;
}

export interface RoomSummaryResponse {
  roomCode: string;
  name: string;
  description: string;
  activeParticipants: number;
  maxParticipants: number;
  roomType: RoomType;
  status: RoomStatus;
  hasPassword: boolean;
  createdAt: string;
  expiresAt: string;
}

export interface RoomDetailResponse {
  roomCode: string;
  name: string;
  description: string;
  createdByGuestId: string;
  activeParticipants: number;
  maxParticipants: number;
  roomType: RoomType;
  status: RoomStatus;
  hasPassword: boolean;
  createdAt: string;
  expiresAt: string;
  participants: ParticipantResponse[];
}

export interface CreateRoomRequest {
  name: string;
  description?: string;
  maxParticipants: number;
  roomType: 1 | 2;
  password?: string;
  durationMinutes?: number;
}

export interface RealtimeKitTokenResponse {
  roomCode: string;
  meetingId: string;
  participantId: string;
  authToken: string;
  expiresAt: string;
}
