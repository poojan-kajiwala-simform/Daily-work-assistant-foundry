import { Component, OnInit, inject, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { BlockersApi, NotesApi, TasksApi } from '../../core/api/work-api';
import { BlockerDto, NoteDto, TaskDto, TaskHistoryDto } from '../../core/models/api.models';
import { TASK_PRIORITIES, TASK_STATUSES, TaskPriority, TaskStatus } from '../../core/models/work.models';
import { AppEvents } from '../../core/services/app-events.service';
import { ToastService } from '../../core/services/toast.service';
import { dueLabel, formatDate, formatDateTime } from '../../core/util/dates';
import { StatusBadgeComponent } from '../../shared/ui/badges/status-badge';
import { ButtonComponent } from '../../shared/ui/button/button';
import { IconComponent } from '../../shared/ui/icon/icon';
import { ModalComponent } from '../../shared/ui/modal/modal';

@Component({
  selector: 'app-task-detail-modal',
  imports: [ModalComponent, ButtonComponent, StatusBadgeComponent, IconComponent, RouterLink],
  template: `
    <app-modal [title]="t().title" size="lg" (closed)="closed.emit()">
      <div class="top">
        <label>Status
          <select class="mini-select" [value]="t().status" (change)="setStatus($any($event.target).value)">
            @for (s of statuses; track s.value) { <option [value]="s.value" [selected]="s.value === t().status">{{ s.label }}</option> }
          </select>
        </label>
        <label>Priority
          <select class="mini-select" [value]="t().priority" (change)="setPriority($any($event.target).value)">
            @for (p of priorities; track p.value) { <option [value]="p.value" [selected]="p.value === t().priority">{{ p.label }}</option> }
          </select>
        </label>
        <span [class]="'due ' + due().tone"><app-icon name="calendar" [size]="13" /> {{ due().text }}</span>
        @if (t().completedAt) { <span class="due"><app-icon name="check" [size]="13" /> Completed {{ dt(t().completedAt) }}</span> }
      </div>

      @if (t().description) { <p class="desc">{{ t().description }}</p> }

      <dl class="facts">
        @if (t().categoryName) { <div><dt>Category</dt><dd>{{ t().categoryName }}</dd></div> }
        @if (t().startDate) { <div><dt>Start</dt><dd>{{ d(t().startDate) }}</dd></div> }
        @if (t().dueDate) { <div><dt>Due</dt><dd>{{ d(t().dueDate) }}</dd></div> }
        @if (t().tags.length) { <div><dt>Tags</dt><dd>@for (g of t().tags; track g) { <span class="chip">#{{ g }}</span> }</dd></div> }
        @if (t().dependsOnTaskTitle) { <div><dt>Depends on</dt><dd>{{ t().dependsOnTaskTitle }}</dd></div> }
        @if (t().blockerDescription) { <div><dt>Blocker</dt><dd>{{ t().blockerDescription }}</dd></div> }
        @if (t().comments) { <div><dt>Comments</dt><dd>{{ t().comments }}</dd></div> }
      </dl>

      @if (blockers().length) {
        <h3 class="section-title">Blockers</h3>
        <ul class="plain">
          @for (b of blockers(); track b.id) {
            <li><app-status-badge [status]="b.status" /> <a routerLink="/blockers" (click)="closed.emit()">{{ b.title }}</a></li>
          }
        </ul>
      }

      @if (notes().length) {
        <h3 class="section-title">Related notes</h3>
        <ul class="plain">
          @for (n of notes(); track n.id) {
            <li><span class="due">{{ d(n.noteDate) }}</span> <a routerLink="/notes" [queryParams]="{ note: n.id }" (click)="closed.emit()">{{ n.content.slice(0, 90) }}{{ n.content.length > 90 ? '…' : '' }}</a></li>
          }
        </ul>
      }

      <h3 class="section-title">History</h3>
      <ul class="history">
        @for (h of history(); track h.id) {
          <li>
            <span class="when">{{ dt(h.changedAt) }}</span>
            @if (h.field === 'Created') { <span>Task created</span> }
            @else { <span><strong>{{ h.field }}</strong>: {{ h.oldValue ?? '—' }} <app-icon name="arrow" [size]="12" /> {{ h.newValue ?? '—' }}</span> }
          </li>
        } @empty { <li class="text-muted-2">No history yet.</li> }
      </ul>

      <ng-container modal-footer>
        <button appButton variant="ghost" (click)="remove.emit(t())"><app-icon name="trash" [size]="15" /> Delete</button>
        <button appButton variant="primary" (click)="edit.emit(t())"><app-icon name="edit" [size]="15" /> Edit</button>
      </ng-container>
    </app-modal>
  `,
  styles: `
    .top { display: flex; flex-wrap: wrap; gap: 1rem; align-items: center; margin-bottom: 1rem;
      label { display: inline-flex; align-items: center; gap: 0.4rem; font-size: 0.75rem; color: var(--c-muted); } }
    .due { display: inline-flex; align-items: center; gap: 0.3rem; }
    .desc { white-space: pre-wrap; color: var(--c-text-2); }
    .facts { display: grid; gap: 0.5rem; margin: 0 0 1.25rem;
      div { display: grid; grid-template-columns: 96px 1fr; gap: 0.75rem; }
      dt { color: var(--c-muted); font-weight: 500; } dd { margin: 0; white-space: pre-wrap; display: flex; flex-wrap: wrap; gap: 4px; } }
    .plain { list-style: none; padding: 0; margin: 0 0 1.25rem; display: grid; gap: 0.4rem; li { display: flex; gap: 0.6rem; align-items: baseline; } }
    .history { list-style: none; padding: 0; margin: 0; display: grid; gap: 0.4rem; font-size: 0.8125rem;
      li { display: flex; gap: 0.75rem; align-items: baseline; flex-wrap: wrap; } .when { color: var(--c-muted); min-width: 110px; font-size: 0.75rem; } }
  `,
})
export class TaskDetailModalComponent implements OnInit {
  readonly task = input.required<TaskDto>();
  readonly closed = output<void>();
  readonly edit = output<TaskDto>();
  readonly remove = output<TaskDto>();

  private readonly tasks = inject(TasksApi);
  private readonly notesApi = inject(NotesApi);
  private readonly blockersApi = inject(BlockersApi);
  private readonly events = inject(AppEvents);
  private readonly toast = inject(ToastService);

  protected readonly statuses = TASK_STATUSES;
  protected readonly priorities = TASK_PRIORITIES;
  /** Local working copy so quick changes show instantly. */
  protected readonly t = signal<TaskDto>(null!);
  protected readonly history = signal<TaskHistoryDto[]>([]);
  protected readonly notes = signal<NoteDto[]>([]);
  protected readonly blockers = signal<BlockerDto[]>([]);

  protected d = formatDate;
  protected dt = formatDateTime;
  protected due = () => dueLabel(this.t().dueDate, this.t().status === 'Completed');

  ngOnInit() {
    this.t.set(this.task());
    this.reloadHistory();
    this.notesApi.list({ taskId: this.task().id }).subscribe(n => this.notes.set(n));
    this.blockersApi.list({ taskId: this.task().id }).subscribe(b => this.blockers.set(b));
  }

  protected setStatus(status: TaskStatus) {
    this.tasks.setStatus(this.t().id, status).subscribe(u => this.applied(u, 'Status updated'));
  }

  protected setPriority(priority: TaskPriority) {
    this.tasks.setPriority(this.t().id, priority).subscribe(u => this.applied(u, 'Priority updated'));
  }

  private applied(updated: TaskDto, message: string) {
    this.t.set(updated);
    this.toast.success(message);
    this.events.changed();
    this.reloadHistory();
  }

  private reloadHistory() {
    this.tasks.history(this.task().id).subscribe(h => this.history.set(h));
  }
}
