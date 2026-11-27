import { Injectable, signal } from '@angular/core';
import RealtimeKitClient from '@cloudflare/realtimekit';

export type VoiceConnectionStatus = 'idle' | 'connecting' | 'connected' | 'reconnecting' | 'disconnected' | 'error';

export interface MediaDeviceOption {
  deviceId: string;
  label: string;
}

@Injectable({ providedIn: 'root' })
export class RealtimeKitAudioService {
  private meeting: Awaited<ReturnType<typeof RealtimeKitClient.init>> | null = null;

  readonly status = signal<VoiceConnectionStatus>('idle');
  readonly isMuted = signal<boolean>(false);
  readonly micPermissionDenied = signal<boolean>(false);
  readonly errorMessage = signal<string | null>(null);
  readonly audioInputs = signal<MediaDeviceOption[]>([]);
  readonly audioOutputs = signal<MediaDeviceOption[]>([]);
  readonly selectedAudioInputId = signal<string>('');
  readonly selectedAudioOutputId = signal<string>('');

  async requestMicrophonePermission(): Promise<boolean> {
    this.micPermissionDenied.set(false);
    try {
      const stream = await navigator.mediaDevices.getUserMedia({ audio: true });
      stream.getTracks().forEach((t) => t.stop());
      await this.refreshDevices();
      return true;
    } catch {
      this.micPermissionDenied.set(true);
      this.errorMessage.set('Microphone permission was denied. Please allow microphone access to join voice chat.');
      return false;
    }
  }

  async joinVoiceSession(authToken: string): Promise<void> {
    this.status.set('connecting');
    this.errorMessage.set(null);

    try {
      this.meeting = await RealtimeKitClient.init({
        authToken,
        defaults: {
          audio: true,
          video: false
        }
      });

      this.meeting.self.on('audioUpdate', ({ audioEnabled }: { audioEnabled: boolean }) => {
        this.isMuted.set(!audioEnabled);
      });

      this.meeting.meta.on('socketConnectionUpdate', ({ state }: { state: string }) => {
        if (state === 'connected') {
          this.status.set('connected');
        } else if (state === 'reconnecting') {
          this.status.set('reconnecting');
        } else if (state === 'disconnected' || state === 'failed') {
          this.status.set('disconnected');
        }
      });

      await this.meeting.join();
      this.isMuted.set(!this.meeting.self.audioEnabled);
      this.status.set('connected');
      await this.refreshDevices();
    } catch (err) {
      this.status.set('error');
      this.errorMessage.set(err instanceof Error ? err.message : 'Failed to connect to RealtimeKit voice session.');
      throw err;
    }
  }

  async toggleMute(): Promise<boolean> {
    if (!this.meeting) {
      const next = !this.isMuted();
      this.isMuted.set(next);
      return next;
    }

    if (this.meeting.self.audioEnabled) {
      await this.meeting.self.disableAudio();
      this.isMuted.set(true);
    } else {
      await this.meeting.self.enableAudio();
      this.isMuted.set(false);
    }

    return this.isMuted();
  }

  async selectAudioInput(deviceId: string): Promise<void> {
    this.selectedAudioInputId.set(deviceId);
    if (this.meeting?.self) {
      const devices = await this.meeting.self.getAudioDevices();
      const target = devices.find((d) => d.deviceId === deviceId);
      if (target) {
        await this.meeting.self.setDevice(target);
      }
    }
  }

  async selectAudioOutput(deviceId: string): Promise<void> {
    this.selectedAudioOutputId.set(deviceId);
    if (this.meeting?.self) {
      const devices = await this.meeting.self.getSpeakerDevices();
      const target = devices.find((d) => d.deviceId === deviceId);
      if (target) {
        await this.meeting.self.setDevice(target);
      }
    }
  }

  async refreshDevices(): Promise<void> {
    if (!navigator.mediaDevices?.enumerateDevices) return;
    const devices = await navigator.mediaDevices.enumerateDevices();

    const inputs = devices
      .filter((d) => d.kind === 'audioinput')
      .map((d, idx) => ({ deviceId: d.deviceId, label: d.label || `Microphone ${idx + 1}` }));

    const outputs = devices
      .filter((d) => d.kind === 'audiooutput')
      .map((d, idx) => ({ deviceId: d.deviceId, label: d.label || `Speaker ${idx + 1}` }));

    this.audioInputs.set(inputs);
    this.audioOutputs.set(outputs);

    if (!this.selectedAudioInputId() && inputs.length > 0) {
      this.selectedAudioInputId.set(inputs[0].deviceId);
    }
    if (!this.selectedAudioOutputId() && outputs.length > 0) {
      this.selectedAudioOutputId.set(outputs[0].deviceId);
    }
  }

  async leaveSession(): Promise<void> {
    if (this.meeting) {
      try {
        await this.meeting.leave();
      } catch {
        // Ignore cleanup errors
      }
      this.meeting = null;
    }
    this.status.set('disconnected');
    this.isMuted.set(false);
  }
}
