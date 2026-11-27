import { Injectable, signal } from '@angular/core';

export type ColorSchemePreference = 'light dark' | 'light' | 'dark';

const STORAGE_KEY = 'color-scheme';

@Injectable({ providedIn: 'root' })
export class ThemeService {
  readonly preference = signal<ColorSchemePreference>(this.readStoredPreference());

  constructor() {
    this.applyMeta(this.preference());
    if (typeof window !== 'undefined') {
      window.addEventListener('storage', (event) => {
        if (event.key === STORAGE_KEY) {
          const next = this.readStoredPreference();
          this.preference.set(next);
          this.applyMeta(next);
        }
      });
    }
  }

  isCurrentlyDark(): boolean {
    const pref = this.preference();
    if (pref === 'dark') return true;
    if (pref === 'light') return false;
    return typeof window !== 'undefined' && window.matchMedia('(prefers-color-scheme: dark)').matches;
  }

  toggle(): void {
    const systemDark = typeof window !== 'undefined' && window.matchMedia('(prefers-color-scheme: dark)').matches;
    const target: 'light' | 'dark' = this.isCurrentlyDark() ? 'light' : 'dark';
    const matchesSystem = (target === 'dark') === systemDark;

    if (matchesSystem) {
      try {
        localStorage.removeItem(STORAGE_KEY);
      } catch {
        // Ignore storage errors
      }
      this.preference.set('light dark');
      this.applyMeta('light dark');
    } else {
      try {
        localStorage.setItem(STORAGE_KEY, target);
      } catch {
        // Ignore storage errors
      }
      this.preference.set(target);
      this.applyMeta(target);
    }
  }

  private readStoredPreference(): ColorSchemePreference {
    try {
      const value = localStorage.getItem(STORAGE_KEY);
      if (value === 'light' || value === 'dark') {
        return value;
      }
    } catch {
      // Ignore storage errors
    }
    return 'light dark';
  }

  private applyMeta(value: ColorSchemePreference): void {
    if (typeof document === 'undefined') return;
    const meta = document.querySelector<HTMLMetaElement>('meta[name="color-scheme"]');
    if (meta) {
      meta.content = value;
    }
  }
}
