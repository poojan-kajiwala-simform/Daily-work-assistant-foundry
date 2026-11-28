import { Component, OnInit, inject, input, output, signal } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { TasksApi, LookupApi } from '../../core/api/work-api';
import { SaveTaskRequest, TaskDto } from '../../core/models/api.models';
import { TASK_PRIORITIES, TASK_STATUSES, TaskPriority, TaskStatus } from '../../core/models/work.models';
import { AppEvents } from '../../core/services/app-events.service';
import { ToastService } from '../../core/services/toast.service';
import { ButtonComponent } from '../../shared/ui/button/button';
import { SelectComponent, SelectOption } from '../../shared/ui/form/select';
import { TextInputComponent } from '../../shared/ui/form/text-input';
import { TextareaComponent } from '../../shared/ui/form/textarea';
import { ModalComponent } from '../../shared/ui/modal/modal';

function dueAfterStart(group: AbstractControl): ValidationErrors | null {
  const start = group.get('startDate')?.value, due = group.get('dueDate')?.value;
  return start && due && due < start ? { dateOrder: true } : null;
}

/** Create / edit dialog for a task. Used from the Tasks page, the dashboard and the header Quick Add. */
@Component({
  selector: 'app-task-form-modal',
  imports: [ReactiveFormsModule, ModalComponent, ButtonComponent, TextInputComponent, TextareaComponent, SelectComponent],
  template: `
    <app-modal [title]="task() ? 'Edit task' : 'New task'" size="lg" (closed)="closed.emit()">
      <form id="task-form" [formGroup]="form" (ngSubmit)="save()" novalidate>
        <div class="form-grid">
          <app-input class="full" formControlName="title" label="Title" [required]="true" placeholder="What needs to be done?" />
          <app-textarea class="full" formControlName="description" label="Description" [rows]="3" />

          <app-select formControlName="status" label="Status" [options]="statuses" />
          <app-select formControlName="priority" label="Priority" [options]="priorities" />

          <app-input formControlName="startDate" label="Start date" type="date" />
          <app-input formControlName="dueDate" label="Due date" type="date"
                     [error]="form.hasError('dateOrder') ? 'Due date cannot be before the start date.' : ''" />

          <app-input formControlName="category" label="Category" list="category-options" placeholder="e.g. Backend" />
          <app-input formControlName="tags" label="Tags" placeholder="comma, separated" hint="Up to 10 tags" />
          <datalist id="category-options">@for (c of categoryNames(); track c) { <option [value]="c"></option> }</datalist>

          <app-select class="full" formControlName="dependsOn" label="Depends on" placeholder="No dependency"
                      [options]="dependencyOptions()" hint="Only if this task cannot start before another finishes." />

          <app-textarea class="full" formControlName="blockerDescription" label="Blocker" [rows]="2"
                        hint="What is blocking this task? Track formal blockers in the Blockers module." />
          <app-textarea class="full" formControlName="comments" label="Additional comments" [rows]="2" />
        </div>
      </form>
      <ng-container modal-footer>
        <button appButton (click)="closed.emit()">Cancel</button>
        <button appButton variant="primary" type="submit" form="task-form" [loading]="saving()">
          {{ task() ? 'Save changes' : 'Create task' }}
        </button>
      </ng-container>
    </app-modal>
  `,
})
export class TaskFormModalComponent implements OnInit {
  /** Existing task to edit; omit to create. */
  readonly task = input<TaskDto | null>(null);
  /** Pre-selected status for new tasks (e.g. Kanban column "+"). */
  readonly initialStatus = input<TaskStatus>('NotStarted');
  readonly saved = output<TaskDto>();
  readonly closed = output<void>();

  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly api = inject(TasksApi);
  private readonly lookup = inject(LookupApi);
  private readonly toast = inject(ToastService);
  private readonly events = inject(AppEvents);

  protected readonly statuses: SelectOption[] = [...TASK_STATUSES];
  protected readonly priorities: SelectOption[] = [...TASK_PRIORITIES];
  protected readonly saving = signal(false);
  protected readonly categoryNames = signal<string[]>([]);
  protected readonly dependencyOptions = signal<SelectOption[]>([]);

  protected readonly form = this.fb.group({
    title: ['', [Validators.required, Validators.maxLength(200)]],
    description: ['', Validators.maxLength(4000)],
    status: ['NotStarted' as string | number],
    priority: ['Medium' as string | number],
    startDate: [''],
    dueDate: [''],
    category: ['', Validators.maxLength(80)],
    tags: [''],
    dependsOn: ['' as string | number],
    blockerDescription: ['', Validators.maxLength(2000)],
    comments: ['', Validators.maxLength(4000)],
  }, { validators: dueAfterStart });

  ngOnInit() {
    const t = this.task();
    if (t) {
      this.form.patchValue({
        title: t.title, description: t.description ?? '', status: t.status, priority: t.priority,
        startDate: t.startDate ?? '', dueDate: t.dueDate ?? '', category: t.categoryName ?? '',
        tags: t.tags.join(', '), dependsOn: t.dependsOnTaskId ?? '',
        blockerDescription: t.blockerDescription ?? '', comments: t.comments ?? '',
      });
    } else {
      this.form.patchValue({ status: this.initialStatus() });
    }
    this.lookup.categories().subscribe(c => this.categoryNames.set(c.map(x => x.name)));
    this.api.list({ sort: 'Created' }).subscribe(all => this.dependencyOptions.set(
      all.filter(x => x.id !== t?.id && (x.status !== 'Completed' || x.id === t?.dependsOnTaskId))
         .map(x => ({ value: x.id, label: x.title }))));
  }

  protected save() {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.saving()) return;

    const v = this.form.getRawValue();
    const tags = v.tags.split(',').map(s => s.trim()).filter(Boolean);
    if (tags.length > 10) { this.toast.error('Please use at most 10 tags.'); return; }

    const body: SaveTaskRequest = {
      title: v.title.trim(),
      description: v.description.trim() || null,
      status: v.status as TaskStatus,
      priority: v.priority as TaskPriority,
      startDate: v.startDate || null,
      dueDate: v.dueDate || null,
      categoryName: v.category.trim() || null,
      tags,
      blockerDescription: v.blockerDescription.trim() || null,
      comments: v.comments.trim() || null,
      dependsOnTaskId: v.dependsOn === '' || v.dependsOn == null ? null : Number(v.dependsOn),
    };

    this.saving.set(true);
    const t = this.task();
    (t ? this.api.update(t.id, body) : this.api.create(body)).subscribe({
      next: saved => {
        this.saving.set(false);
        this.toast.success(t ? 'Task updated' : 'Task created');
        this.events.changed();
        this.saved.emit(saved);
        this.closed.emit();
      },
      error: () => this.saving.set(false),
    });
  }
}
