import { Component, input, output } from '@angular/core';
import { TaskDto } from '../../core/models/api.models';
import { TASK_STATUSES, TaskStatus } from '../../core/models/work.models';
import { dueLabel } from '../../core/util/dates';
import { PriorityIndicatorComponent } from '../../shared/ui/badges/status-badge';
import { IconComponent } from '../../shared/ui/icon/icon';

@Component({
  selector: 'app-task-list',
  imports: [PriorityIndicatorComponent, IconComponent],
  template: `
    <ul class="rows surface" role="list">
      @for (t of tasks(); track t.id) {
        <li class="item" [class.done]="t.status === 'Completed'">
          <button type="button" class="check" [class.on]="t.status === 'Completed'"
                  [attr.aria-label]="t.status === 'Completed' ? 'Reopen ' + t.title : 'Mark ' + t.title + ' as completed'"
                  (click)="toggle.emit(t)">
            @if (t.status === 'Completed') { <app-icon name="check" [size]="14" /> }
          </button>

          <button type="button" class="main" (click)="open.emit(t)">
            <span class="title">{{ t.title }}</span>
            <span class="meta">
              @if (t.categoryName) { <span class="chip accent">{{ t.categoryName }}</span> }
              @for (tag of t.tags; track tag) { <span class="chip">#{{ tag }}</span> }
              @if (t.dependsOnTaskTitle) { <span class="chip" title="Depends on"><app-icon name="link" [size]="11" /> {{ t.dependsOnTaskTitle }}</span> }
              @if (t.noteIds.length) { <span class="chip"><app-icon name="notes" [size]="11" /> {{ t.noteIds.length }}</span> }
            </span>
          </button>

          <app-priority-indicator class="prio" [priority]="t.priority" />
          <span class="due" [class]="'due ' + due(t).tone">{{ due(t).text }}</span>

          <select class="mini-select stat" [attr.aria-label]="'Status of ' + t.title" [value]="t.status"
                  (change)="statusChange.emit({ task: t, status: $any($event.target).value })">
            @for (s of statuses; track s.value) { <option [value]="s.value" [selected]="s.value === t.status">{{ s.label }}</option> }
          </select>

          <span class="actions">
            <button type="button" class="icon-btn" [attr.aria-label]="'Edit ' + t.title" (click)="edit.emit(t)"><app-icon name="edit" [size]="16" /></button>
            <button type="button" class="icon-btn danger" [attr.aria-label]="'Delete ' + t.title" (click)="remove.emit(t)"><app-icon name="trash" [size]="16" /></button>
          </span>
        </li>
      }
    </ul>
  `,
  styleUrl: './task-list.scss',
})
export class TaskListComponent {
  readonly tasks = input.required<TaskDto[]>();
  readonly open = output<TaskDto>();
  readonly edit = output<TaskDto>();
  readonly remove = output<TaskDto>();
  readonly toggle = output<TaskDto>();
  readonly statusChange = output<{ task: TaskDto; status: TaskStatus }>();

  protected readonly statuses = TASK_STATUSES;
  protected due = (t: TaskDto) => dueLabel(t.dueDate, t.status === 'Completed');
}
