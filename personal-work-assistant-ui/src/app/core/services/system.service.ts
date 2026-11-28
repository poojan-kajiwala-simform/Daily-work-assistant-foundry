import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, OnDestroy, computed, inject, signal } from '@angular/core';
import { SILENT_ERRORS } from '../http/error.interceptor';
import { AiStatusDto, HealthDto } from '../models/system.models';

const silent = () => ({ context: new HttpContext().set(SILENT_ERRORS, true) });

/** Backend connectivity + local AI runtime status. Polls faster while the model is starting or downloading. */
@Injectable({ providedIn: 'root' })
export class SystemService implements OnDestroy {
  private http = inject(HttpClient);

  readonly health = signal<HealthDto | null>(null);
  readonly apiReachable = signal<boolean | null>(null); // null = not yet known
  readonly ai = signal<AiStatusDto | null>(null);

  /** True when the local chat model can accept requests. */
  readonly aiReady = computed(() => this.ai()?.state === 'Available');

  /** Why AI actions are unavailable (shown as a tooltip / hint), or '' when ready. */
  readonly aiHint = computed(() => {
    const s = this.ai();
    if (!s) return 'Checking local AI…';
    switch (s.state) {
      case 'Available': return '';
      case 'Initializing': return 'Local AI is starting…';
      case 'ModelLoading': return s.progressPercent != null ? `Downloading the local model (${s.progressPercent}%)…` : 'Loading the local model…';
      case 'Error': return `Local AI failed to start: ${s.message}`;
      default: return 'Local AI is off. Start it from Settings.';
    }
  });

  private timer?: ReturnType<typeof setTimeout>;
  private started = false;

  start() {
    if (this.started) return;
    this.started = true;
    this.refresh();
  }

  refresh() {
    this.http.get<HealthDto>('/api/health', silent()).subscribe({
      next: h => { this.health.set(h); this.apiReachable.set(true); },
      error: () => { this.health.set(null); this.apiReachable.set(false); },
    });
    this.http.get<AiStatusDto>('/api/ai/status', silent()).subscribe({
      next: s => { this.ai.set(s); this.schedule(); },
      error: () => {
        this.ai.set({ state: 'Unavailable', message: 'API unreachable', chatModel: null, embeddingModel: null, progressPercent: null, embeddingsAvailable: false });
        this.schedule();
      },
    });
  }

  private schedule() {
    clearTimeout(this.timer);
    const busy = this.ai()?.state === 'Initializing' || this.ai()?.state === 'ModelLoading';
    this.timer = setTimeout(() => this.refresh(), busy ? 1500 : 10_000);
  }

  ngOnDestroy() { clearTimeout(this.timer); }
}
