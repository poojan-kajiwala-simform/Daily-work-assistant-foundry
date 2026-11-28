import { Injectable, inject, signal } from '@angular/core';
import { Subscription } from 'rxjs';
import { AiApi } from '../api/ai-api';
import { PrioritizationResult } from '../models/ai.models';
import { todayIso } from '../util/dates';

/** Holds today's AI focus suggestion so it survives navigation. Never auto-generates: the user asks for it. */
@Injectable({ providedIn: 'root' })
export class InsightStore {
  private readonly api = inject(AiApi);

  readonly result = signal<PrioritizationResult | null>(null);
  readonly loading = signal(false);
  readonly error = signal('');
  private day = todayIso();
  private sub?: Subscription;

  /** The cached result, or null once the calendar day has changed. */
  current(): PrioritizationResult | null {
    if (this.day !== todayIso()) { this.result.set(null); this.day = todayIso(); }
    return this.result();
  }

  generate() {
    this.sub?.unsubscribe();
    this.loading.set(true);
    this.error.set('');
    this.sub = this.api.prioritize().subscribe({
      next: r => { this.result.set(r); this.day = todayIso(); this.loading.set(false); },
      error: err => {
        this.error.set(err?.error?.detail ?? err?.error?.title ?? 'Could not generate a focus suggestion.');
        this.loading.set(false);
      },
    });
  }

  cancel() { this.sub?.unsubscribe(); this.loading.set(false); }
}
