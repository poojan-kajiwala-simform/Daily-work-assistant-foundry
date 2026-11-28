import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AiApi } from '../../core/api/ai-api';
import { AiModel, IndexStatus } from '../../core/models/system.models';
import { ConfirmService } from '../../core/services/confirm.service';
import { SystemService } from '../../core/services/system.service';
import { ToastService } from '../../core/services/toast.service';
import { ButtonComponent } from '../../shared/ui/button/button';
import { IconComponent } from '../../shared/ui/icon/icon';

@Component({
  selector: 'app-settings-page',
  imports: [FormsModule, ButtonComponent, IconComponent],
  templateUrl: './settings-page.html',
  styleUrl: './settings-page.scss',
})
export class SettingsPageComponent {
  private readonly api = inject(AiApi);
  private readonly toast = inject(ToastService);
  private readonly confirm = inject(ConfirmService);
  protected readonly system = inject(SystemService);

  protected readonly status = this.system.ai;
  protected readonly busy = computed(() => this.status()?.state === 'Initializing' || this.status()?.state === 'ModelLoading');
  protected readonly canStart = computed(() => this.status()?.state === 'Unavailable' || this.status()?.state === 'Error');

  protected readonly models = signal<AiModel[] | null>(null);
  protected readonly loadingModels = signal(false);
  protected chatChoice = '';
  protected embedChoice = '';

  protected readonly index = signal<IndexStatus | null>(null);
  protected readonly reindexing = signal(false);
  protected readonly working = signal(false);

  protected readonly chatModels = computed(() => (this.models() ?? []).filter(m => m.task === 'chat-completion'));
  protected readonly embedModels = computed(() => (this.models() ?? []).filter(m => m.task === 'embeddings'));

  constructor() {
    this.system.refresh();
    this.loadIndex();
  }

  protected start() {
    this.working.set(true);
    this.api.initialize().subscribe({
      next: () => { this.working.set(false); this.system.refresh(); },
      error: () => this.working.set(false),
    });
  }

  protected loadModels() {
    this.loadingModels.set(true);
    this.api.models().subscribe({
      next: m => {
        this.models.set(m);
        this.chatChoice = this.status()?.chatModel ?? '';
        this.embedChoice = this.status()?.embeddingModel ?? '';
        this.loadingModels.set(false);
      },
      error: () => this.loadingModels.set(false),
    });
  }

  protected label(m: AiModel): string {
    const size = m.sizeMb ? (m.sizeMb >= 1024 ? `${(m.sizeMb / 1024).toFixed(1)} GB` : `${m.sizeMb} MB`) : 'size unknown';
    return `${m.alias} — ${size}${m.cached ? ' · downloaded' : ''}`;
  }

  protected selectedNeedsDownload(): AiModel[] {
    return [this.chatModels().find(m => m.alias === this.chatChoice), this.embedModels().find(m => m.alias === this.embedChoice)]
      .filter((m): m is AiModel => !!m && !m.cached);
  }

  protected async apply() {
    const downloads = this.selectedNeedsDownload();
    const total = downloads.reduce((s, m) => s + (m.sizeMb ?? 0), 0);
    if (downloads.length && !(await this.confirm.confirm({
      title: 'Download model?',
      message: `${downloads.map(m => m.alias).join(' and ')} will be downloaded to this computer (about ${total >= 1024 ? (total / 1024).toFixed(1) + ' GB' : total + ' MB'}) and run locally.`,
      confirmText: 'Download and switch',
    }))) return;

    this.working.set(true);
    this.api.selectModels(this.chatChoice, this.embedChoice || null).subscribe({
      next: () => { this.working.set(false); this.toast.info('Switching models…'); this.system.refresh(); },
      error: () => this.working.set(false),
    });
  }

  protected loadIndex() { this.api.indexStatus().subscribe({ next: i => this.index.set(i), error: () => this.index.set(null) }); }

  protected reindex() {
    this.reindexing.set(true);
    this.api.reindex().subscribe({
      next: i => { this.index.set(i); this.reindexing.set(false); this.toast.success('Search index updated'); },
      error: () => this.reindexing.set(false),
    });
  }
}
