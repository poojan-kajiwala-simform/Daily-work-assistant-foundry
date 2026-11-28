import { Component, OnInit, inject, input, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { BlockersApi, TasksApi } from '../../core/api/work-api';
import { BlockerDto } from '../../core/models/api.models';
import { BLOCKER_STATUSES, BlockerStatus } from '../../core/models/work.models';
import { AppEvents } from '../../core/services/app-events.service';
import { ToastService } from '../../core/services/toast.service';
import { todayIso } from '../../core/util/dates';
import { ButtonComponent } from '../../shared/ui/button/button';
import { SelectComponent, SelectOption } from '../../shared/ui/form/select';
import { TextInputComponent } from '../../shared/ui/form/text-input';
import { TextareaComponent } from '../../shared/ui/form/textarea';
import { ModalComponent } from '../../shared/ui/modal/modal';

@Component({
  selector: 'app-blocker-form-modal',
  imports: [ReactiveFormsModule, ModalComponent, ButtonComponent, TextInputComponent, TextareaComponent, SelectComponent],
  template: `
    <app-modal [title]="blocker() ? 'Edit blocker' : 'New blocker'" size="md" (closed)="closed.emit()">
      <form id="blocker-form" [formGroup]="form" (ngSubmit)="save()" novalidate>
        <div class="form-grid">
          <app-input class="full" formControlName="title" label="Title" [required]="true" placeholder="What is blocking you?" />
          <app-textarea class="full" formControlName="description" label="Description" [rows]="3" />
          <app-select formControlName="taskId" label="Related task" placeholder="None" [options]="taskOptions()" />
          <app-input formControlName="identifiedOn" label="Date identified" type="date" />
          <app-select formControlName="status" label="Status" [options]="statuses" />
          <div></div>
          <app-textarea class="full" formControlName="impact" label="Impact" [rows]="2" hint="What does this delay or prevent?" />
          @if (form.controls.status.value === 'Resolved') {
            <app-textarea class="full" formControlName="resolutionNotes" label="Resolution notes" [rows]="2" />
          }
        </div>
      </form>
      <ng-container modal-footer>
        <button appButton (click)="closed.emit()">Cancel</button>
        <button appButton variant="primary" type="submit" form="blocker-form" [loading]="saving()">
          {{ blocker() ? 'Save changes' : 'Add blocker' }}
        </button>
      </ng-container>
    </app-modal>
  `,
})
export class BlockerFormModalComponent implements OnInit {
  readonly blocker = input<BlockerDto | null>(null);
  /** Pre-link a new blocker to a task. */
  readonly taskId = input<number | null>(null);
  readonly closed = output<void>();
  readonly saved = output<BlockerDto>();

  private readonly fb = inject(FormBuilder).nonNullable;
  private readonly api = inject(BlockersApi);
  private readonly tasks = inject(TasksApi);
  private readonly toast = inject(ToastService);
  private readonly events = inject(AppEvents);

  protected readonly statuses: SelectOption[] = [...BLOCKER_STATUSES];
  protected readonly taskOptions = signal<SelectOption[]>([]);
  protected readonly saving = signal(false);

  protected readonly form = this.fb.group({
    title: ['', [Validators.required, Validators.maxLength(200)]],
    description: ['', Validators.maxLength(4000)],
    taskId: ['' as string | number],
    identifiedOn: [todayIso()],
    status: ['Open' as string | number],
    impact: ['', Validators.maxLength(2000)],
    resolutionNotes: ['', Validators.maxLength(4000)],
  });

  ngOnInit() {
    const b = this.blocker();
    if (b) {
      this.form.patchValue({
        title: b.title, description: b.description ?? '', taskId: b.taskId ?? '', identifiedOn: b.identifiedOn,
        status: b.status, impact: b.impact ?? '', resolutionNotes: b.resolutionNotes ?? '',
      });
    } else if (this.taskId()) {
      this.form.patchValue({ taskId: this.taskId()! });
    }
    this.tasks.list({ sort: 'Created' }).subscribe(all =>
      this.taskOptions.set(all.map(t => ({ value: t.id, label: t.title }))));
  }

  protected save() {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.saving()) return;
    const v = this.form.getRawValue();
    const body = {
      title: v.title.trim(),
      description: v.description.trim() || null,
      taskId: v.taskId === '' || v.taskId == null ? null : Number(v.taskId),
      identifiedOn: v.identifiedOn || null,
      status: v.status as BlockerStatus,
      impact: v.impact.trim() || null,
      resolutionNotes: v.resolutionNotes.trim() || null,
    };
    this.saving.set(true);
    const b = this.blocker();
    (b ? this.api.update(b.id, body) : this.api.create(body)).subscribe({
      next: saved => {
        this.saving.set(false);
        this.toast.success(b ? 'Blocker updated' : 'Blocker added');
        this.events.changed();
        this.saved.emit(saved);
        this.closed.emit();
      },
      error: () => this.saving.set(false),
    });
  }
}
