import { Component, DestroyRef, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { LookupApi, TasksApi } from '../../core/api/work-api';
import { NameCount, TaskDto, TaskQuery, TaskSort, TaskView } from '../../core/models/api.models';
import { TASK_PRIORITIES, TASK_STATUSES, TaskPriority, TaskStatus } from '../../core/models/work.models';
import { AppEvents } from '../../core/services/app-events.service';
import { ConfirmService } from '../../core/services/confirm.service';
import { SystemService } from '../../core/services/system.service';
import { ToastService } from '../../core/services/toast.service';
import { ButtonComponent } from '../../shared/ui/button/button';
import { EmptyStateComponent } from '../../shared/ui/empty-state/empty-state';
import { IconComponent } from '../../shared/ui/icon/icon';
import { SkeletonComponent } from '../../shared/ui/skeleton/skeleton';
import { TaskBoardComponent } from './task-board';
import { TaskDetailModalComponent } from './task-detail-modal';
import { TaskFormModalComponent } from './task-form-modal';
import { PrioritizeModalComponent } from './prioritize-modal';
import { TaskListComponent } from './task-list';

type Mode = 'list' | 'board';
const MODE_KEY = 'pwa.tasks.mode';

@Component({
  selector: 'app-tasks-page',
  imports: [ButtonComponent, IconComponent, EmptyStateComponent, SkeletonComponent, TaskListComponent, TaskBoardComponent,
    TaskFormModalComponent, TaskDetailModalComponent, PrioritizeModalComponent],
  templateUrl: './tasks-page.html',
  styleUrl: './tasks-page.scss',
})
export class TasksPageComponent {
  private readonly api = inject(TasksApi);
  private readonly lookup = inject(LookupApi);
  private readonly toast = inject(ToastService);
  private readonly confirm = inject(ConfirmService);
  private readonly events = inject(AppEvents);
  private readonly route = inject(ActivatedRoute);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly views: { value: TaskView; label: string }[] = [
    { value: 'All', label: 'All' }, { value: 'Today', label: 'Today' },
    { value: 'Overdue', label: 'Overdue' }, { value: 'Upcoming', label: 'Upcoming' },
  ];
  protected readonly statuses = TASK_STATUSES;
  protected readonly priorities = TASK_PRIORITIES;
  protected readonly sorts: { value: TaskSort; label: string }[] = [
    { value: 'Priority', label: 'Priority' }, { value: 'DueDate', label: 'Due date' }, { value: 'Created', label: 'Created' },
  ];

  // filters
  protected readonly mode = signal<Mode>(this.loadMode());
  protected readonly view = signal<TaskView>('All');
  protected readonly q = signal('');
  protected readonly status = signal<TaskStatus | ''>('');
  protected readonly priority = signal<TaskPriority | ''>('');
  protected readonly category = signal('');
  protected readonly sort = signal<TaskSort>('Priority');
  protected readonly desc = signal(true);

  // data
  protected readonly tasks = signal<TaskDto[]>([]);
  protected readonly categories = signal<NameCount[]>([]);
  protected readonly loading = signal(true);
  protected readonly failed = signal(false);

  // dialogs
  protected readonly editing = signal<TaskDto | null | undefined>(undefined); // undefined = closed, null = new
  protected readonly newStatus = signal<TaskStatus>('NotStarted');
  protected readonly viewing = signal<TaskDto | null>(null);
  protected readonly prioritizing = signal(false);
  protected readonly system = inject(SystemService);

  private searchTimer?: ReturnType<typeof setTimeout>;

  constructor() {
    // Deep links: /tasks?view=Overdue, /tasks?q=text, /tasks?task=12 (opens the detail dialog). Re-evaluated on every
    // navigation because the component is reused when only the query string changes (e.g. from global search).
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(params => {
      const v = params.get('view');
      if (v && this.views.some(x => x.value === v)) this.view.set(v as TaskView);
      if (params.has('q')) this.q.set(params.get('q') ?? '');
      const id = Number(params.get('task'));
      if (id) this.api.get(id).subscribe({ next: t => this.viewing.set(t), error: () => {} });
    });

    // Reload whenever a filter changes or any module reports a data change.
    effect(() => {
      this.events.version();
      const query = this.query();
      untracked(() => this.load(query));
    });
    this.lookup.categories().subscribe(c => this.categories.set(c));
    this.destroyRef.onDestroy(() => clearTimeout(this.searchTimer));
  }

  private query(): TaskQuery {
    return {
      view: this.view(), q: this.q().trim() || undefined,
      status: this.mode() === 'board' ? '' : this.status(), // board columns already split by status
      priority: this.priority(), category: this.category() || undefined,
      sort: this.sort(), desc: this.desc(),
    };
  }

  private load(query: TaskQuery) {
    this.api.list(query).subscribe({
      next: t => { this.tasks.set(t); this.loading.set(false); this.failed.set(false); },
      error: () => { this.loading.set(false); this.failed.set(true); },
    });
  }

  protected reload() { this.events.changed(); }

  protected hasFilters() {
    return !!(this.q().trim() || this.status() || this.priority() || this.category() || this.view() !== 'All');
  }

  protected clearFilters() {
    this.q.set(''); this.status.set(''); this.priority.set(''); this.category.set(''); this.view.set('All');
  }

  protected onSearch(value: string) {
    clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => this.q.set(value), 250);
  }

  protected setMode(m: Mode) {
    this.mode.set(m);
    try { localStorage.setItem(MODE_KEY, m); } catch { /* storage unavailable */ }
  }

  private loadMode(): Mode {
    try { return localStorage.getItem(MODE_KEY) === 'board' ? 'board' : 'list'; } catch { return 'list'; }
  }

  protected newTask(status: TaskStatus = 'NotStarted') { this.newStatus.set(status); this.editing.set(null); }

  protected changeStatus(e: { task: TaskDto; status: TaskStatus }) {
    this.api.setStatus(e.task.id, e.status).subscribe({
      next: () => { this.toast.success(`Moved to ${this.statuses.find(s => s.value === e.status)?.label}`); this.events.changed(); },
      error: () => this.events.changed(), // revert optimistic UI (drag/drop) to server truth
    });
  }

  protected toggle(task: TaskDto) {
    this.changeStatus({ task, status: task.status === 'Completed' ? 'InProgress' : 'Completed' });
  }

  protected async remove(task: TaskDto) {
    const ok = await this.confirm.confirm({
      title: 'Delete task?', message: `"${task.title}" will be removed from your task list.`, confirmText: 'Delete', danger: true,
    });
    if (!ok) return;
    this.api.delete(task.id).subscribe(() => {
      this.toast.success('Task deleted');
      this.viewing.set(null);
      this.events.changed();
    });
  }
}
