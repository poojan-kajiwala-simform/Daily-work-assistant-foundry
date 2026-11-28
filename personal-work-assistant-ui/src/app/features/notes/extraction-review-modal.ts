import { Component, DestroyRef, OnInit, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Subscription } from 'rxjs';
import { AiApi } from '../../core/api/ai-api';
import { ExtractedBlocker, ExtractedTask, ExtractionDraft } from '../../core/models/ai.models';
import { NoteDto, SaveBlockerRequest, SaveTaskRequest } from '../../core/models/api.models';
import { TASK_PRIORITIES, TASK_STATUSES, TaskPriority, TaskStatus } from '../../core/models/work.models';
import { AppEvents } from '../../core/services/app-events.service';
import { ToastService } from '../../core/services/toast.service';
import { ButtonComponent } from '../../shared/ui/button/button';
import { IconComponent } from '../../shared/ui/icon/icon';
import { ModalComponent } from '../../shared/ui/modal/modal';

export interface EditableTask {
  include: boolean;
  title: string;
  description: string;
  status: TaskStatus;
  /** '' = the note did not state a priority. */
  priority: TaskPriority | '';
  dueDate: string;
  evidence: string | null;
  kind: 'action' | 'followUp';
  duplicateOf: string | null;
}

export interface EditableBlocker { include: boolean; title: string; description: string; evidence: string | null; }

/** Default used only when the user keeps a task whose priority the note did not state. */
export const DEFAULT_PRIORITY: TaskPriority = 'Medium';

export function toEditableTask(t: ExtractedTask): EditableTask {
  return {
    // Possible duplicates start unchecked so the user decides.
    include: t.possibleDuplicateOfTaskId == null,
    title: t.title, description: t.description ?? '', status: t.status, priority: t.priority ?? '',
    dueDate: t.dueDate ?? '', evidence: t.evidence, kind: t.kind, duplicateOf: t.possibleDuplicateTitle,
  };
}

export function toSaveTask(t: EditableTask): SaveTaskRequest {
  return {
    title: t.title.trim(), description: t.description.trim() || null, status: t.status,
    priority: t.priority || DEFAULT_PRIORITY, startDate: null, dueDate: t.dueDate || null,
    categoryName: null, tags: [], blockerDescription: null, comments: null, dependsOnTaskId: null,
  };
}

/**
 * Review screen for AI-extracted work items. The model's suggestions are never saved automatically:
 * the user edits, includes or excludes each item, then confirms.
 */
@Component({
  selector: 'app-extraction-review-modal',
  imports: [FormsModule, ModalComponent, ButtonComponent, IconComponent],
  template: `
    <app-modal title="Convert note into tasks" size="lg" (closed)="cancel()">
      @switch (phase()) {
        @case ('loading') {
          <div class="state">
            <span class="spin" aria-hidden="true"></span>
            <p class="lead">The local model is reading your note…</p>
            <p class="hint">Running on this computer, so it can take up to a minute. Nothing is saved until you confirm.</p>
          </div>
        }
        @case ('error') {
          <div class="state">
            <app-icon name="error" [size]="28" />
            <p class="lead">{{ error() }}</p>
            <button appButton (click)="run()">Try again</button>
          </div>
        }
        @case ('review') {
          <p class="intro">
            Review what the AI found. Edit anything, untick what you don't want, then confirm.
            <strong>Priorities and due dates are only filled in when your note states them.</strong>
          </p>
          @for (w of draft()!.warnings; track w) { <p class="warn"><app-icon name="info" [size]="14" /> {{ w }}</p> }

          @if (tasks.length) {
            <h3 class="section-title">Tasks ({{ includedTasks() }} of {{ tasks.length }} selected)</h3>
            <ul class="items">
              @for (t of tasks; track $index) {
                <li class="item" [class.off]="!t.include">
                  <label class="check"><input type="checkbox" [(ngModel)]="t.include" [attr.aria-label]="'Include ' + t.title" /></label>
                  <div class="fields">
                    <div class="row1">
                      <input class="in title" [(ngModel)]="t.title" aria-label="Task title" maxlength="200" />
                      @if (t.kind === 'followUp') { <span class="chip">Follow-up</span> }
                    </div>
                    <textarea class="in" rows="2" [(ngModel)]="t.description" placeholder="Description (optional)" aria-label="Description"></textarea>
                    <div class="row2">
                      <label>Status
                        <select class="mini-select" [(ngModel)]="t.status">@for (s of statuses; track s.value) { <option [value]="s.value">{{ s.label }}</option> }</select>
                      </label>
                      <label>Priority
                        <select class="mini-select" [(ngModel)]="t.priority">
                          <option value="">Not specified</option>
                          @for (p of priorities; track p.value) { <option [value]="p.value">{{ p.label }}</option> }
                        </select>
                      </label>
                      <label>Due
                        <input class="mini-select" type="date" [(ngModel)]="t.dueDate" />
                      </label>
                    </div>
                    @if (!t.priority) { <p class="note">The note doesn't state a priority — it will be saved as {{ defaultPriority }}.</p> }
                    @if (t.duplicateOf) { <p class="dup"><app-icon name="warning" [size]="13" /> Similar to your existing task “{{ t.duplicateOf }}”.</p> }
                    @if (t.evidence) { <blockquote>“{{ t.evidence }}”</blockquote> }
                  </div>
                </li>
              }
            </ul>
          }

          @if (blockers.length) {
            <h3 class="section-title">Possible blockers ({{ includedBlockers() }} of {{ blockers.length }} selected)</h3>
            <ul class="items">
              @for (b of blockers; track $index) {
                <li class="item" [class.off]="!b.include">
                  <label class="check"><input type="checkbox" [(ngModel)]="b.include" [attr.aria-label]="'Include blocker ' + b.title" /></label>
                  <div class="fields">
                    <input class="in title" [(ngModel)]="b.title" aria-label="Blocker title" maxlength="200" />
                    <textarea class="in" rows="2" [(ngModel)]="b.description" placeholder="Description (optional)" aria-label="Blocker description"></textarea>
                    @if (b.evidence) { <blockquote>“{{ b.evidence }}”</blockquote> }
                  </div>
                </li>
              }
            </ul>
          }

          @if (!tasks.length && !blockers.length) {
            <div class="state"><app-icon name="inbox" [size]="28" /><p class="lead">Nothing actionable was found in this note.</p></div>
          }
        }
      }

      <ng-container modal-footer>
        @if (phase() === 'review') {
          <span class="me-auto small text-muted-2">Model: {{ draft()!.model }}</span>
          <button appButton (click)="cancel()">Discard</button>
          <button appButton variant="primary" [loading]="saving()" [disabled]="includedTasks() + includedBlockers() === 0 || hasEmptyTitle()" (click)="confirm()">
            Create {{ includedTasks() }} task{{ includedTasks() === 1 ? '' : 's' }}@if (includedBlockers()) { and {{ includedBlockers() }} blocker{{ includedBlockers() === 1 ? '' : 's' }} }
          </button>
        } @else {
          <button appButton (click)="cancel()">{{ phase() === 'loading' ? 'Cancel' : 'Close' }}</button>
        }
      </ng-container>
    </app-modal>
  `,
  styleUrl: './extraction-review-modal.scss',
})
export class ExtractionReviewModalComponent implements OnInit {
  readonly note = input.required<NoteDto>();
  readonly closed = output<void>();

  private readonly api = inject(AiApi);
  private readonly toast = inject(ToastService);
  private readonly events = inject(AppEvents);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly statuses = TASK_STATUSES;
  protected readonly priorities = TASK_PRIORITIES;
  protected readonly defaultPriority = DEFAULT_PRIORITY;

  protected readonly phase = signal<'loading' | 'review' | 'error'>('loading');
  protected readonly error = signal('');
  protected readonly draft = signal<ExtractionDraft | null>(null);
  protected readonly saving = signal(false);

  // Plain mutable arrays bound with ngModel; counts are recomputed on every change event.
  protected tasks: EditableTask[] = [];
  protected blockers: EditableBlocker[] = [];

  private sub?: Subscription;

  ngOnInit() {
    this.run();
    this.destroyRef.onDestroy(() => this.sub?.unsubscribe());
  }

  protected includedTasks = () => this.tasks.filter(t => t.include).length;
  protected includedBlockers = () => this.blockers.filter(b => b.include).length;
  protected hasEmptyTitle = () => this.tasks.some(t => t.include && !t.title.trim()) || this.blockers.some(b => b.include && !b.title.trim());

  protected run() {
    this.phase.set('loading');
    this.sub?.unsubscribe();
    this.sub = this.api.extract(this.note().id).subscribe({
      next: d => {
        this.draft.set(d);
        this.tasks = d.tasks.map(toEditableTask);
        this.blockers = d.blockers.map((b: ExtractedBlocker) => ({ include: true, title: b.title, description: b.description ?? '', evidence: b.evidence }));
        this.phase.set('review');
      },
      error: err => {
        this.error.set(err?.error?.detail ?? err?.error?.title ?? 'Could not read the note with the local model.');
        this.phase.set('error');
      },
    });
  }

  /** Closing while the request is running aborts it, which cancels the model call on the server. */
  protected cancel() {
    this.sub?.unsubscribe();
    this.closed.emit();
  }

  protected confirm() {
    if (this.saving() || this.hasEmptyTitle()) return;
    const noteDate = this.note().noteDate;
    const tasks = this.tasks.filter(t => t.include).map(toSaveTask);
    const blockers: SaveBlockerRequest[] = this.blockers.filter(b => b.include).map(b => ({
      title: b.title.trim(), description: b.description.trim() || null, taskId: null, identifiedOn: noteDate,
      status: 'Open', impact: null, resolutionNotes: null,
    }));

    this.saving.set(true);
    this.api.confirmExtraction(this.note().id, { tasks, blockers }).subscribe({
      next: r => {
        this.saving.set(false);
        this.toast.success(`Created ${r.tasks.length} task${r.tasks.length === 1 ? '' : 's'}${r.blockers.length ? ` and ${r.blockers.length} blocker${r.blockers.length === 1 ? '' : 's'}` : ''}`);
        this.events.changed();
        this.closed.emit();
      },
      error: () => this.saving.set(false),
    });
  }
}
