import { Injectable, signal } from '@angular/core';
import RealtimeKitClient from '@cloudflare/realtimekit';

export type VoiceConnectionStatus = 'idle' | 'connecting' | 'connected' | 'reconnecting' | 'disconnected' | 'error';

export interface MediaDeviceOption {
  deviceId: string;
  label: string;
}

interface AudioAnalyserEntry {
  guestId: string;
  trackId: string;
  source: MediaStreamAudioSourceNode;
  analyser: AnalyserNode;
  buffer: Uint8Array<ArrayBuffer>;
}

@Injectable({ providedIn: 'root' })
export class RealtimeKitAudioService {
  private meeting: Awaited<ReturnType<typeof RealtimeKitClient.init>> | null = null;
  private readonly remoteAudioElements = new Map<string, HTMLAudioElement>();
  private readonly remoteGuestByParticipantId = new Map<string, string>();
  private readonly analysers = new Map<string, AudioAnalyserEntry>();
  private readonly activeSpeakerExpiry = new Map<string, number>();
  private audioContext: AudioContext | null = null;
  private monitorTimer: ReturnType<typeof setInterval> | null = null;
  private monitorTickCount = 0;
  private userWantsMuted = false;
  private needsAudioRecovery = false;
  private recoveryInFlight: Promise<void> | null = null;
  private recoveryRetryTimer: ReturnType<typeof setTimeout> | null = null;
  private trackedSelfAudioTrack: MediaStreamTrack | null = null;
  private interruptionListenersAttached = false;

  private readonly handleForegroundEvent = (): void => {
    if (typeof document !== 'undefined' && document.visibilityState === 'hidden') {
      return;
    }
    void this.recoverAudioAfterInterruption();
  };

  private readonly handleDeviceChange = (): void => {
    void this.refreshDevices();
    if (this.meeting && !this.userWantsMuted) {
      this.needsAudioRecovery = true;
      void this.recoverAudioAfterInterruption();
    }
  };

  private readonly handleLocalTrackEnded = (): void => {
    if (!this.userWantsMuted) {
      this.needsAudioRecovery = true;
      if (typeof document === 'undefined' || document.visibilityState === 'visible') {
        void this.recoverAudioAfterInterruption();
      }
    }
  };

  private readonly handleLocalTrackMute = (): void => {
    if (!this.userWantsMuted) {
      this.needsAudioRecovery = true;
    }
  };

  private readonly handleLocalTrackUnmute = (): void => {
    if (!this.userWantsMuted && this.meeting?.self.audioTrack) {
      const myGuestId = this.meeting.self.customParticipantId;
      if (myGuestId) {
        this.attachAnalyser(myGuestId, this.meeting.self.audioTrack);
      }
    }
  };

  readonly status = signal<VoiceConnectionStatus>('idle');
  readonly isMuted = signal<boolean>(false);
  readonly micPermissionDenied = signal<boolean>(false);
  readonly audioPlaybackBlocked = signal<boolean>(false);
  readonly errorMessage = signal<string | null>(null);
  readonly audioInputs = signal<MediaDeviceOption[]>([]);
  readonly audioOutputs = signal<MediaDeviceOption[]>([]);
  readonly selectedAudioInputId = signal<string>('');
  readonly selectedAudioOutputId = signal<string>('');
  readonly speakingGuestIds = signal<ReadonlySet<string>>(new Set());
  readonly speakingSecondsByGuestId = signal<ReadonlyMap<string, number>>(new Map());

  isSpeaking(guestId: string): boolean {
    return this.speakingGuestIds().has(guestId);
  }

  speakingSeconds(guestId: string): number {
    return this.speakingSecondsByGuestId().get(guestId) ?? 0;
  }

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

  async joinVoiceSession(authToken: string, enableMic = true): Promise<void> {
    this.status.set('connecting');
    this.errorMessage.set(null);
    this.audioPlaybackBlocked.set(false);
    this.userWantsMuted = !enableMic;
    this.needsAudioRecovery = false;

    try {
      this.meeting = await RealtimeKitClient.init({
        authToken,
        defaults: {
          audio: enableMic,
          video: false
        }
      });

      this.meeting.self.on('audioUpdate', ({ audioEnabled, audioTrack }: { audioEnabled: boolean; audioTrack?: MediaStreamTrack }) => {
        this.isMuted.set(!audioEnabled);
        if (audioEnabled && audioTrack) {
          this.bindLocalTrackLifecycle(audioTrack);
        } else if (!this.userWantsMuted) {
          // OS/call interruption disabled or ended the mic track while user wanted to stay unmuted
          this.needsAudioRecovery = true;
        }

        const myGuestId = this.meeting?.self.customParticipantId;
        if (myGuestId) {
          if (audioEnabled && audioTrack) {
            this.attachAnalyser(myGuestId, audioTrack);
          } else {
            this.detachAnalyser(myGuestId);
          }
        }
      });

      this.meeting.participants.on('activeSpeaker', ({ peerId, volume }: { peerId: string; volume: number }) => {
        if (volume <= 0) return;
        const guestId = this.resolveGuestId(peerId);
        if (guestId) {
          this.activeSpeakerExpiry.set(guestId, Date.now() + 1200);
        }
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

      this.meeting.participants.joined.on('participantJoined', (participant) => {
        const guestId = participant.customParticipantId || participant.id;
        this.remoteGuestByParticipantId.set(participant.id, guestId);
        if (participant.audioEnabled && participant.audioTrack) {
          void this.attachRemoteAudio(participant.id, participant.audioTrack, guestId);
        }
      });

      this.meeting.participants.joined.on('audioUpdate', (participant, { audioEnabled, audioTrack }) => {
        const guestId = participant.customParticipantId || participant.id;
        this.remoteGuestByParticipantId.set(participant.id, guestId);
        if (audioEnabled && audioTrack) {
          void this.attachRemoteAudio(participant.id, audioTrack, guestId);
        } else {
          this.detachRemoteAudio(participant.id);
        }
      });

      this.meeting.participants.joined.on('participantLeft', (participant) => {
        this.detachRemoteAudio(participant.id);
        this.remoteGuestByParticipantId.delete(participant.id);
      });

      this.meeting.participants.joined.on('participantsCleared', () => {
        this.clearRemoteAudio();
      });

      await this.meeting.join();

      const myGuestId = this.meeting.self.customParticipantId;
      if (this.meeting.self.audioEnabled && this.meeting.self.audioTrack) {
        this.bindLocalTrackLifecycle(this.meeting.self.audioTrack);
        if (myGuestId) {
          this.attachAnalyser(myGuestId, this.meeting.self.audioTrack);
        }
      }

      for (const participant of this.meeting.participants.joined.values()) {
        const guestId = participant.customParticipantId || participant.id;
        this.remoteGuestByParticipantId.set(participant.id, guestId);
        if (participant.audioEnabled && participant.audioTrack) {
          void this.attachRemoteAudio(participant.id, participant.audioTrack, guestId);
        }
      }

      this.attachInterruptionListeners();
      this.startSpeakingMonitor();
      this.isMuted.set(!this.meeting.self.audioEnabled);
      this.userWantsMuted = !this.meeting.self.audioEnabled;
      this.status.set('connected');
      await this.refreshDevices();
    } catch (err) {
      this.status.set('error');
      this.errorMessage.set(err instanceof Error ? err.message : 'Failed to connect to RealtimeKit voice session.');
      throw err;
    }
  }

  async toggleMute(): Promise<boolean> {
    const nextMuted = !this.isMuted();
    await this.setMuted(nextMuted);
    return this.isMuted();
  }

  async setMuted(muted: boolean): Promise<void> {
    this.userWantsMuted = muted;
    this.needsAudioRecovery = false;

    if (!this.meeting) {
      this.isMuted.set(muted);
      return;
    }

    if (muted) {
      if (this.meeting.self.audioEnabled) {
        await this.meeting.self.disableAudio();
      }
      this.isMuted.set(true);
    } else {
      await this.enableFreshLocalAudio();
      this.isMuted.set(false);
    }
  }

  async muteRemoteParticipant(guestId: string): Promise<void> {
    if (!this.meeting) return;
    for (const participant of this.meeting.participants.joined.values()) {
      const pGuestId = participant.customParticipantId || participant.id;
      if (pGuestId === guestId && typeof participant.disableAudio === 'function') {
        try {
          await participant.disableAudio();
        } catch {
          // Preset may restrict direct remote mute; SignalR fallback handles client mute
        }
      }
    }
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

    for (const audioEl of this.remoteAudioElements.values()) {
      await this.applySinkId(audioEl, deviceId);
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
    this.detachInterruptionListeners();
    if (this.recoveryRetryTimer) {
      clearTimeout(this.recoveryRetryTimer);
      this.recoveryRetryTimer = null;
    }
    this.unbindLocalTrackLifecycle();
    this.needsAudioRecovery = false;
    this.userWantsMuted = false;
    this.stopSpeakingMonitor();
    this.clearRemoteAudio();
    this.remoteGuestByParticipantId.clear();
    this.speakingGuestIds.set(new Set());
    this.speakingSecondsByGuestId.set(new Map());
    this.audioPlaybackBlocked.set(false);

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

  async resumeRemoteAudio(): Promise<void> {
    if (this.audioContext && (this.audioContext.state === 'suspended' || (this.audioContext.state as string) === 'interrupted')) {
      try {
        await this.audioContext.resume();
      } catch {
        // Ignore resume errors
      }
    }

    let anyBlocked = false;
    for (const audioEl of this.remoteAudioElements.values()) {
      try {
        if (audioEl.paused) {
          await audioEl.play();
        }
      } catch {
        anyBlocked = true;
      }
    }
    this.audioPlaybackBlocked.set(anyBlocked);
  }

  async recoverAudioAfterInterruption(): Promise<void> {
    if (!this.meeting || this.status() === 'disconnected' || this.status() === 'idle') {
      return;
    }
    if (this.recoveryInFlight) {
      return this.recoveryInFlight;
    }

    this.recoveryInFlight = (async () => {
      try {
        await this.resumeRemoteAudio();

        if (this.userWantsMuted) {
          return;
        }

        const currentTrack = this.meeting?.self.audioTrack;
        const trackBroken =
          !this.meeting?.self.audioEnabled ||
          !currentTrack ||
          currentTrack.readyState === 'ended' ||
          currentTrack.muted;

        if (this.needsAudioRecovery || trackBroken) {
          await this.enableFreshLocalAudio();
          this.needsAudioRecovery = false;
          this.isMuted.set(false);
        }
      } catch {
        // OS may still be releasing the audio hardware right after a call ends; retry once shortly
        if (!this.recoveryRetryTimer && !this.userWantsMuted && this.meeting) {
          this.recoveryRetryTimer = setTimeout(() => {
            this.recoveryRetryTimer = null;
            void this.recoverAudioAfterInterruption();
          }, 1200);
        }
      } finally {
        this.recoveryInFlight = null;
      }
    })();

    return this.recoveryInFlight;
  }

  private async enableFreshLocalAudio(): Promise<void> {
    if (!this.meeting) return;

    const existingTrack = this.meeting.self.audioTrack;
    const needsReset =
      !this.meeting.self.audioEnabled ||
      !existingTrack ||
      existingTrack.readyState === 'ended' ||
      existingTrack.muted;

    if (needsReset && this.meeting.self.audioEnabled) {
      try {
        await this.meeting.self.disableAudio();
      } catch {
        // Ignore disable errors on already-ended tracks
      }
    }

    try {
      await this.meeting.self.enableAudio();
    } catch {
      // Fallback: acquire a fresh MediaStreamTrack directly if SDK enableAudio fails
      const deviceId = this.selectedAudioInputId();
      const stream = await navigator.mediaDevices.getUserMedia({
        audio: deviceId ? { deviceId: { exact: deviceId } } : true
      });
      const freshTrack = stream.getAudioTracks()[0];
      if (freshTrack) {
        await this.meeting.self.enableAudio(freshTrack);
      }
    }

    const updatedTrack = this.meeting.self.audioTrack;
    if (!updatedTrack || updatedTrack.readyState === 'ended') {
      const deviceId = this.selectedAudioInputId();
      const stream = await navigator.mediaDevices.getUserMedia({
        audio: deviceId ? { deviceId: { exact: deviceId } } : true
      });
      const freshTrack = stream.getAudioTracks()[0];
      if (freshTrack) {
        await this.meeting.self.enableAudio(freshTrack);
      }
    }

    const activeTrack = this.meeting.self.audioTrack;
    if (activeTrack) {
      this.bindLocalTrackLifecycle(activeTrack);
      const myGuestId = this.meeting.self.customParticipantId;
      if (myGuestId) {
        this.attachAnalyser(myGuestId, activeTrack);
      }
    }
  }

  private bindLocalTrackLifecycle(track: MediaStreamTrack): void {
    if (this.trackedSelfAudioTrack === track) return;
    this.unbindLocalTrackLifecycle();
    this.trackedSelfAudioTrack = track;
    track.addEventListener('ended', this.handleLocalTrackEnded);
    track.addEventListener('mute', this.handleLocalTrackMute);
    track.addEventListener('unmute', this.handleLocalTrackUnmute);
  }

  private unbindLocalTrackLifecycle(): void {
    if (!this.trackedSelfAudioTrack) return;
    this.trackedSelfAudioTrack.removeEventListener('ended', this.handleLocalTrackEnded);
    this.trackedSelfAudioTrack.removeEventListener('mute', this.handleLocalTrackMute);
    this.trackedSelfAudioTrack.removeEventListener('unmute', this.handleLocalTrackUnmute);
    this.trackedSelfAudioTrack = null;
  }

  private attachInterruptionListeners(): void {
    if (this.interruptionListenersAttached || typeof window === 'undefined') return;
    this.interruptionListenersAttached = true;
    document.addEventListener('visibilitychange', this.handleForegroundEvent);
    window.addEventListener('focus', this.handleForegroundEvent);
    window.addEventListener('pageshow', this.handleForegroundEvent);
    navigator.mediaDevices?.addEventListener?.('devicechange', this.handleDeviceChange);
  }

  private detachInterruptionListeners(): void {
    if (!this.interruptionListenersAttached || typeof window === 'undefined') return;
    this.interruptionListenersAttached = false;
    document.removeEventListener('visibilitychange', this.handleForegroundEvent);
    window.removeEventListener('focus', this.handleForegroundEvent);
    window.removeEventListener('pageshow', this.handleForegroundEvent);
    navigator.mediaDevices?.removeEventListener?.('devicechange', this.handleDeviceChange);
  }

  private async attachRemoteAudio(participantId: string, track: MediaStreamTrack, guestId: string): Promise<void> {
    this.attachAnalyser(guestId, track);

    let audioEl = this.remoteAudioElements.get(participantId);
    if (!audioEl) {
      audioEl = new Audio();
      audioEl.autoplay = true;
      audioEl.setAttribute('playsinline', 'true');
      this.remoteAudioElements.set(participantId, audioEl);
    }

    audioEl.srcObject = new MediaStream([track]);

    const outputId = this.selectedAudioOutputId();
    if (outputId) {
      await this.applySinkId(audioEl, outputId);
    }

    try {
      await audioEl.play();
      this.audioPlaybackBlocked.set(false);
    } catch {
      this.audioPlaybackBlocked.set(true);
    }
  }

  private detachRemoteAudio(participantId: string): void {
    const guestId = this.remoteGuestByParticipantId.get(participantId);
    if (guestId) {
      this.detachAnalyser(guestId);
    }

    const audioEl = this.remoteAudioElements.get(participantId);
    if (!audioEl) return;
    audioEl.pause();
    audioEl.srcObject = null;
    this.remoteAudioElements.delete(participantId);
  }

  private clearRemoteAudio(): void {
    for (const participantId of Array.from(this.remoteAudioElements.keys())) {
      this.detachRemoteAudio(participantId);
    }
  }

  private resolveGuestId(peerId: string): string | null {
    if (this.meeting?.self.id === peerId) {
      return this.meeting.self.customParticipantId || peerId;
    }
    const mapped = this.remoteGuestByParticipantId.get(peerId);
    if (mapped) return mapped;
    const participant = this.meeting?.participants.joined.get(peerId);
    return participant ? participant.customParticipantId || participant.id : null;
  }

  private ensureAudioContext(): AudioContext | null {
    if (typeof window === 'undefined') return null;
    const Ctor = window.AudioContext || (window as Window & { webkitAudioContext?: typeof AudioContext }).webkitAudioContext;
    if (!Ctor) return null;
    if (!this.audioContext) {
      this.audioContext = new Ctor();
    }
    if (this.audioContext.state === 'suspended') {
      void this.audioContext.resume().catch(() => {});
    }
    return this.audioContext;
  }

  private attachAnalyser(guestId: string, track: MediaStreamTrack): void {
    const existing = this.analysers.get(guestId);
    if (existing?.trackId === track.id) return;
    if (existing) {
      this.detachAnalyser(guestId);
    }

    const ctx = this.ensureAudioContext();
    if (!ctx) return;

    try {
      const source = ctx.createMediaStreamSource(new MediaStream([track]));
      const analyser = ctx.createAnalyser();
      analyser.fftSize = 256;
      source.connect(analyser);

      this.analysers.set(guestId, {
        guestId,
        trackId: track.id,
        source,
        analyser,
        buffer: new Uint8Array(analyser.fftSize)
      });
    } catch {
      // Ignore tracks that cannot be attached to an AudioContext
    }
  }

  private detachAnalyser(guestId: string): void {
    const entry = this.analysers.get(guestId);
    if (entry) {
      try {
        entry.source.disconnect();
      } catch {
        // Ignore disconnect errors
      }
      this.analysers.delete(guestId);
    }
    this.activeSpeakerExpiry.delete(guestId);
  }

  private startSpeakingMonitor(): void {
    this.stopSpeakingMonitor();
    this.monitorTickCount = 0;

    this.monitorTimer = setInterval(() => {
      const now = Date.now();
      const active = new Set<string>();

      for (const entry of this.analysers.values()) {
        entry.analyser.getByteTimeDomainData(entry.buffer);
        let maxDeviation = 0;
        for (let i = 0; i < entry.buffer.length; i++) {
          const deviation = Math.abs(entry.buffer[i] - 128);
          if (deviation > maxDeviation) {
            maxDeviation = deviation;
          }
        }
        if (maxDeviation >= 5) {
          active.add(entry.guestId);
          this.activeSpeakerExpiry.set(entry.guestId, now + 900);
        }
      }

      for (const [guestId, expiresAt] of this.activeSpeakerExpiry.entries()) {
        if (expiresAt > now) {
          active.add(guestId);
        } else {
          this.activeSpeakerExpiry.delete(guestId);
        }
      }

      this.speakingGuestIds.set(active);

      this.monitorTickCount++;
      if (this.monitorTickCount % 4 === 0 && active.size > 0) {
        this.speakingSecondsByGuestId.update((prev) => {
          const next = new Map(prev);
          for (const guestId of active) {
            next.set(guestId, (next.get(guestId) ?? 0) + 1);
          }
          return next;
        });
      }
    }, 250);
  }

  private stopSpeakingMonitor(): void {
    if (this.monitorTimer) {
      clearInterval(this.monitorTimer);
      this.monitorTimer = null;
    }
    for (const guestId of Array.from(this.analysers.keys())) {
      this.detachAnalyser(guestId);
    }
    this.activeSpeakerExpiry.clear();
    if (this.audioContext) {
      void this.audioContext.close().catch(() => {});
      this.audioContext = null;
    }
  }

  private async applySinkId(audioEl: HTMLAudioElement, deviceId: string): Promise<void> {
    const sinkEl = audioEl as HTMLAudioElement & { setSinkId?: (id: string) => Promise<void> };
    if (typeof sinkEl.setSinkId === 'function') {
      try {
        await sinkEl.setSinkId(deviceId);
      } catch {
        // Ignore unsupported or unavailable output device
      }
    }
  }
}
