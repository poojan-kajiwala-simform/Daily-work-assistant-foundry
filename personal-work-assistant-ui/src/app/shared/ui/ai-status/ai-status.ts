import { Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AiState } from '../../../core/models/system.models';
import { SystemService } from '../../../core/services/system.service';

const LABELS: Record<AiState, string> = {
  Available: 'AI ready', Initializing: 'AI starting…', ModelLoading: 'Loading model…',
  Unavailable: 'AI offline', Error: 'AI error',
};

/** Header chip showing local AI runtime state; links to Settings where it can be started or reconfigured. */
@Component({
  selector: 'app-ai-status',
  imports: [RouterLink],
  template: `
    <a class="chip" [class]="'chip ' + state()" routerLink="/settings" [attr.title]="tooltip()" role="status" [attr.aria-label]="'Local AI status: ' + label()">
      <span class="dot" [class.pulse]="busy()"></span>
      <span class="txt">{{ label() }}</span>
    </a>
  `,
  styles: `
    .chip { display: inline-flex; align-items: center; gap: 0.45rem; height: 30px; padding: 0 0.7rem; border-radius: 999px;
      border: 1px solid var(--c-border); background: var(--c-surface); font-size: 0.75rem; font-weight: 550; color: var(--c-text-2); white-space: nowrap;
      &:hover { border-color: var(--c-border-strong); color: var(--c-text); } }
    .dot { width: 8px; height: 8px; border-radius: 50%; background: #98a2b3; }
    .Available .dot { background: #12b76a; }
    .Initializing .dot, .ModelLoading .dot { background: #f79009; }
    .Error .dot { background: var(--c-danger); }
    .pulse { animation: pulse 1.2s ease-in-out infinite; }
    @keyframes pulse { 50% { opacity: 0.35; } }
    @media (max-width: 575.98px) { .txt { display: none; } .chip { padding: 0 0.55rem; } }
  `,
})
export class AiStatusComponent {
  private readonly system = inject(SystemService);
  protected readonly state = computed<AiState>(() => this.system.ai()?.state ?? 'Unavailable');
  protected readonly busy = computed(() => this.state() === 'Initializing' || this.state() === 'ModelLoading');
  protected readonly label = computed(() => {
    const s = this.system.ai();
    if (s?.state === 'ModelLoading' && s.progressPercent != null) return `Downloading ${s.progressPercent}%`;
    return LABELS[this.state()];
  });
  protected readonly tooltip = computed(() => {
    const s = this.system.ai();
    if (!s) return 'Checking AI status…';
    return (s.chatModel ? `${s.message} (chat model: ${s.chatModel})` : s.message) + ' — click for settings';
  });
}
