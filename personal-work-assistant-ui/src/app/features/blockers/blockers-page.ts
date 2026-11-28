import { Component, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { BlockersApi } from '../../core/api/work-api';
import { BlockerDto } from '../../core/models/api.models';
import { AppEvents } from '../../core/services/app-events.service';
import { ConfirmService } from '../../core/services/confirm.service';
import { ToastService } from '../../core/services/toast.service';
import { formatDate, formatDateTime } from '../../core/util/dates';
import { StatusBadgeComponent } from '../../shared/ui/badges/status-badge';
import { ButtonComponent } from '../../shared/ui/button/button';
import { EmptyStateComponent } from '../../shared/ui/empty-state/empty-state';
import { IconComponent } from '../../shared/ui/icon/icon';
import { ModalComponent } from '../../shared/ui/modal/modal';
import { SkeletonComponent } from '../../shared/ui/skeleton/skeleton';
import { BlockerFormModalComponent } from './blocker-form-modal';

type Tab = 'open' | 'resolved' | 'all';

@Component({
  selector: 'app-blockers-page',
  imports: [FormsModule, ButtonComponent, IconComponent, EmptyStateComponent, SkeletonComponent, StatusBadgeComponent,
    ModalComponent, BlockerFormModalComponent],
  templateUrl: './blockers-page.html',
  styleUrl: './blockers-page.scss',
})
export class BlockersPageComponent {
  private readonly api = inject(BlockersApi);
  private readonly toast = inject(ToastService);
  private readonly confirm = inject(ConfirmService);
  private readonly events = inject(AppEvents);

  protected readonly tabs: { value: Tab; label: string }[] = [
    { value: 'open', label: 'Open' }, { value: 'resolved', label: 'Resolved' }, { value: 'all', label: 'All' },
  ];
  protected readonly tab = signal<Tab>('open');
  protected readonly blockers = signal<BlockerDto[]>([]);
  protected readonly loading = signal(true);
  protected readonly editing = signal<BlockerDto | null | undefined>(undefined); // undefined = closed
  protected readonly resolving = signal<BlockerDto | null>(null);
  protected resolutionNotes = '';

  protected d = formatDate;
  protected dt = formatDateTime;

  constructor() {
    effect(() => {
      this.events.version();
      const tab = this.tab();
      untracked(() => this.load(tab));
    });
  }

  private load(tab: Tab) {
    const q = tab === 'open' ? { openOnly: true } : tab === 'resolved' ? { status: 'Resolved' as const } : {};
    this.api.list(q).subscribe({
      next: b => { this.blockers.set(b); this.loading.set(false); },
      error: () => this.loading.set(false),
    });
  }

  protected startResolve(b: BlockerDto) { this.resolutionNotes = b.resolutionNotes ?? ''; this.resolving.set(b); }

  protected confirmResolve() {
    const b = this.resolving();
    if (!b) return;
    this.api.resolve(b.id, this.resolutionNotes.trim() || null).subscribe(() => {
      this.toast.success('Blocker resolved');
      this.resolving.set(null);
      this.events.changed();
    });
  }

  protected reopen(b: BlockerDto) {
    this.api.update(b.id, {
      title: b.title, description: b.description, taskId: b.taskId, identifiedOn: b.identifiedOn,
      status: 'Open', impact: b.impact, resolutionNotes: b.resolutionNotes,
    }).subscribe(() => { this.toast.success('Blocker reopened'); this.events.changed(); });
  }

  protected async remove(b: BlockerDto) {
    const ok = await this.confirm.confirm({
      title: 'Delete blocker?', message: `"${b.title}" and its resolution notes will be removed.`, confirmText: 'Delete', danger: true,
    });
    if (!ok) return;
    this.api.delete(b.id).subscribe(() => { this.toast.success('Blocker deleted'); this.events.changed(); });
  }
}
