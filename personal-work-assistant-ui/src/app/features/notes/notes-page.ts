import { Component, DestroyRef, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { NotesApi } from '../../core/api/work-api';
import { DateOnly, LinkedTaskDto, NoteDto } from '../../core/models/api.models';
import { AppEvents } from '../../core/services/app-events.service';
import { ConfirmService } from '../../core/services/confirm.service';
import { SystemService } from '../../core/services/system.service';
import { ToastService } from '../../core/services/toast.service';
import { formatDate, formatDateTime, todayIso } from '../../core/util/dates';
import { StatusBadgeComponent } from '../../shared/ui/badges/status-badge';
import { ButtonComponent } from '../../shared/ui/button/button';
import { EmptyStateComponent } from '../../shared/ui/empty-state/empty-state';
import { TextInputComponent } from '../../shared/ui/form/text-input';
import { TextareaComponent } from '../../shared/ui/form/textarea';
import { IconComponent } from '../../shared/ui/icon/icon';
import { SkeletonComponent } from '../../shared/ui/skeleton/skeleton';
import { ExtractionReviewModalComponent } from './extraction-review-modal';
import { TaskPickerModalComponent } from './task-picker-modal';

interface DayGroup { date: DateOnly; notes: NoteDto[]; }

@Component({
  selector: 'app-notes-page',
  imports: [ReactiveFormsModule, RouterLink, ButtonComponent, IconComponent, EmptyStateComponent, SkeletonComponent,
    TextInputComponent, TextareaComponent, StatusBadgeComponent, TaskPickerModalComponent, ExtractionReviewModalComponent],
  templateUrl: './notes-page.html',
  styleUrl: './notes-page.scss',
})
export class NotesPageComponent {
  private readonly api = inject(NotesApi);
  private readonly toast = inject(ToastService);
  private readonly confirm = inject(ConfirmService);
  private readonly events = inject(AppEvents);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);
  private readonly fb = inject(FormBuilder).nonNullable;

  protected readonly notes = signal<NoteDto[]>([]);
  protected readonly loading = signal(true);
  protected readonly q = signal('');
  protected readonly date = signal('');
  /** null = nothing open, 'new' = blank editor, number = existing note id */
  protected readonly selected = signal<number | 'new' | null>(null);
  protected readonly linked = signal<LinkedTaskDto[]>([]);
  protected readonly picking = signal(false);
  protected readonly converting = signal(false);
  protected readonly system = inject(SystemService);
  protected readonly saving = signal(false);

  protected readonly form = this.fb.group({
    noteDate: [todayIso(), Validators.required],
    content: ['', [Validators.required, Validators.maxLength(20000)]],
  });

  protected readonly groups = computed<DayGroup[]>(() => {
    const map = new Map<DateOnly, NoteDto[]>();
    for (const n of this.notes()) (map.get(n.noteDate) ?? map.set(n.noteDate, []).get(n.noteDate)!).push(n);
    return [...map].map(([date, notes]) => ({ date, notes }));
  });

  protected readonly current = computed(() => {
    const id = this.selected();
    return typeof id === 'number' ? this.notes().find(n => n.id === id) ?? null : null;
  });

  protected d = formatDate;
  protected dt = formatDateTime;
  private searchTimer?: ReturnType<typeof setTimeout>;
  private pendingOpen: number | null = null;

  constructor() {
    const open = Number(this.route.snapshot.queryParamMap.get('note'));
    if (open) this.pendingOpen = open;

    effect(() => {
      this.events.version();
      const query = { q: this.q().trim() || undefined, date: this.date() || undefined };
      untracked(() => this.load(query));
    });
    this.destroyRef.onDestroy(() => clearTimeout(this.searchTimer));
  }

  private load(query: { q?: string; date?: string }) {
    this.api.list(query).subscribe({
      next: list => {
        this.notes.set(list);
        this.loading.set(false);
        if (this.pendingOpen) {
          const n = list.find(x => x.id === this.pendingOpen);
          this.pendingOpen = null;
          if (n) this.open(n);
        } else if (typeof this.selected() === 'number' && !list.some(n => n.id === this.selected())) {
          // Selected note was removed by filters/deletion; keep editor only if still relevant.
          if (!this.form.dirty) this.selected.set(null);
        }
      },
      error: () => this.loading.set(false),
    });
  }

  protected onSearch(v: string) {
    clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => this.q.set(v), 250);
  }

  protected newNote() {
    this.selected.set('new');
    this.linked.set([]);
    this.form.reset({ noteDate: this.date() || todayIso(), content: '' });
  }

  protected open(n: NoteDto) {
    this.selected.set(n.id);
    this.linked.set(n.tasks);
    this.form.reset({ noteDate: n.noteDate, content: n.content });
  }

  protected close() { this.selected.set(null); }

  protected readonly linkedIds = computed(() => this.linked().map(t => t.id));

  protected applyLinks(tasks: LinkedTaskDto[]) {
    this.linked.set(tasks);
    this.form.markAsDirty();
    this.picking.set(false);
  }

  protected unlink(id: number) {
    this.linked.update(l => l.filter(t => t.id !== id));
    this.form.markAsDirty();
  }

  protected save() {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.saving()) return;
    const v = this.form.getRawValue();
    const body = { content: v.content, noteDate: v.noteDate, taskIds: this.linked().map(t => t.id) };
    const sel = this.selected();

    this.saving.set(true);
    (typeof sel === 'number' ? this.api.update(sel, body) : this.api.create(body)).subscribe({
      next: saved => {
        this.saving.set(false);
        this.toast.success('Note saved');
        this.form.markAsPristine();
        this.selected.set(saved.id);
        this.linked.set(saved.tasks);
        this.events.changed();
      },
      error: () => this.saving.set(false),
    });
  }

  protected async remove() {
    const n = this.current();
    if (!n) return;
    const ok = await this.confirm.confirm({
      title: 'Delete note?', message: 'This note will be removed. Tasks linked to it are not affected.', confirmText: 'Delete', danger: true,
    });
    if (!ok) return;
    this.api.delete(n.id).subscribe(() => {
      this.toast.success('Note deleted');
      this.selected.set(null);
      this.events.changed();
    });
  }

  protected excerpt(s: string) { return s.length > 140 ? s.slice(0, 140).trimEnd() + '…' : s; }
  protected hasFilters() { return !!(this.q().trim() || this.date()); }
  protected clearFilters() { this.q.set(''); this.date.set(''); }
}
