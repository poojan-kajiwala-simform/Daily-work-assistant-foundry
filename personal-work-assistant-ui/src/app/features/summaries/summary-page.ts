import { Component, DestroyRef, computed, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { AiApi, SummaryKind } from '../../core/api/ai-api';
import { SummarySource } from '../../core/models/ai.models';
import { ConfirmService } from '../../core/services/confirm.service';
import { SystemService } from '../../core/services/system.service';
import { ToastService } from '../../core/services/toast.service';
import { addDays, formatDate, formatDateTime, mondayOf, todayIso } from '../../core/util/dates';
import { downloadFile, renderMarkdown } from '../../core/util/markdown';
import { ButtonComponent } from '../../shared/ui/button/button';
import { EmptyStateComponent } from '../../shared/ui/empty-state/empty-state';
import { IconComponent } from '../../shared/ui/icon/icon';
import { SkeletonComponent } from '../../shared/ui/skeleton/skeleton';

/** End-of-day summary (route data kind = 'daily') and weekly progress report ('weekly'): generate, edit, save, copy, export. */
@Component({
  selector: 'app-summary-page',
  imports: [RouterLink, ButtonComponent, IconComponent, EmptyStateComponent, SkeletonComponent],
  templateUrl: './summary-page.html',
  styleUrl: './summary-page.scss',
})
export class SummaryPageComponent {
  private readonly api = inject(AiApi);
  private readonly route = inject(ActivatedRoute);
  private readonly toast = inject(ToastService);
  private readonly confirm = inject(ConfirmService);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly system = inject(SystemService);

  protected readonly kind: SummaryKind = this.route.snapshot.data['kind'];
  protected readonly isWeekly = this.kind === 'weekly';
  protected readonly noun = this.isWeekly ? 'weekly report' : 'end-of-day summary';

  /** Selected day (daily) or the Monday of the selected week (weekly). */
  protected readonly date = signal(this.isWeekly ? mondayOf(todayIso()) : todayIso());
  protected readonly content = signal('');
  private readonly savedContent = signal<string | null>(null); // null = nothing saved for this date
  protected readonly savedAt = signal<string | null>(null);
  protected readonly sources = signal<SummarySource[]>([]);
  protected readonly model = signal<string | null>(null);
  protected readonly tab = signal<'preview' | 'edit'>('preview');

  protected readonly loading = signal(true);
  protected readonly generating = signal(false);
  protected readonly saving = signal(false);
  protected readonly error = signal('');

  protected readonly dirty = computed(() => this.content().trim() !== (this.savedContent() ?? '').trim() && this.content().trim().length > 0);
  protected readonly html = computed(() => renderMarkdown(this.content()));
  protected readonly hasContent = computed(() => this.content().trim().length > 0);
  protected readonly weekEnd = computed(() => addDays(this.date(), 6));
  protected readonly isCurrent = computed(() => this.isWeekly ? this.date() === mondayOf(todayIso()) : this.date() === todayIso());
  protected readonly title = computed(() => this.isWeekly
    ? `Weekly Progress Report — week of ${formatDate(this.date())}`
    : `End-of-Day Summary — ${formatDate(this.date())}`);

  protected d = formatDate;
  protected dt = formatDateTime;
  private genSub?: Subscription;

  constructor() {
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(p => {
      const q = p.get('date');
      if (q && /^\d{4}-\d{2}-\d{2}$/.test(q)) this.date.set(this.isWeekly ? mondayOf(q) : q);
    });
    // Load the saved summary whenever the date changes.
    effect(() => {
      const date = this.date();
      untracked(() => this.loadSaved(date));
    });
    this.destroyRef.onDestroy(() => this.genSub?.unsubscribe());
  }

  private loadSaved(date: string) {
    this.loading.set(true);
    this.error.set('');
    this.sources.set([]);
    this.api.getSummary(this.kind, date).subscribe({
      next: s => {
        this.content.set(s?.content ?? '');
        this.savedContent.set(s?.content ?? null);
        this.savedAt.set(s?.updatedAt ?? null);
        this.model.set(s?.model ?? null);
        this.loading.set(false);
      },
      error: () => { this.loading.set(false); this.error.set('Could not load the saved summary.'); },
    });
  }

  // ---- navigation (guards unsaved edits) ----
  protected async move(deltaDays: number) { await this.go(addDays(this.date(), deltaDays)); }
  protected async goToday() { await this.go(this.isWeekly ? mondayOf(todayIso()) : todayIso()); }
  protected async onPick(value: string) { if (value) await this.go(this.isWeekly ? mondayOf(value) : value); }

  private async go(date: string) {
    if (date === this.date()) return;
    if (this.dirty() && !(await this.confirm.confirm({
      title: 'Discard unsaved changes?', message: `Your edits to this ${this.noun} have not been saved.`, confirmText: 'Discard', danger: true,
    }))) return;
    this.genSub?.unsubscribe();
    this.generating.set(false);
    this.date.set(date);
  }

  // ---- actions ----
  protected async generate() {
    if (this.generating()) return;
    if (this.hasContent() && !(await this.confirm.confirm({
      title: 'Regenerate?', message: `The current text will be replaced with a new draft. Your saved ${this.noun} is not changed until you save.`,
      confirmText: 'Regenerate', danger: false,
    }))) return;

    this.generating.set(true);
    this.error.set('');
    this.genSub?.unsubscribe();
    this.genSub = this.api.generateSummary(this.kind, this.date()).subscribe({
      next: d => {
        this.content.set(d.markdown);
        this.sources.set(d.sources);
        this.model.set(d.model);
        this.tab.set('preview');
        this.generating.set(false);
      },
      error: err => {
        this.generating.set(false);
        this.error.set(err?.error?.detail ?? err?.error?.title ?? 'Could not generate the summary.');
      },
    });
  }

  protected cancelGenerate() { this.genSub?.unsubscribe(); this.generating.set(false); }

  protected save() {
    if (!this.hasContent() || this.saving()) return;
    this.saving.set(true);
    this.api.saveSummary(this.kind, this.date(), this.content(), this.model()).subscribe({
      next: s => {
        this.saving.set(false);
        this.savedContent.set(s.content);
        this.savedAt.set(s.updatedAt);
        this.toast.success(`${this.isWeekly ? 'Weekly report' : 'Summary'} saved`);
      },
      error: () => this.saving.set(false),
    });
  }

  protected async copy() {
    try {
      await navigator.clipboard.writeText(this.content());
      this.toast.success('Copied to clipboard');
    } catch {
      this.toast.error('Copy failed. Select the text in the editor and copy it manually.');
    }
  }

  protected exportMarkdown() { downloadFile(`${this.fileStem()}.md`, this.content(), 'text/markdown;charset=utf-8'); }

  protected exportPdf() {
    this.api.exportPdf(this.title(), this.content()).subscribe(blob => downloadFile(`${this.fileStem()}.pdf`, blob));
  }

  private fileStem() { return `${this.isWeekly ? 'weekly-report' : 'daily-summary'}-${this.date()}`; }

  protected link(s: SummarySource): { path: string; params: Record<string, unknown> } {
    return s.type === 'task' ? { path: '/tasks', params: { task: s.id } }
      : s.type === 'note' ? { path: '/notes', params: { note: s.id } } : { path: '/blockers', params: {} };
  }
}
