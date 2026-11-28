import { CdkDrag, CdkDragDrop, CdkDragPlaceholder, CdkDropList, CdkDropListGroup, moveItemInArray, transferArrayItem } from '@angular/cdk/drag-drop';
import { Component, computed, effect, input, output, signal } from '@angular/core';
import { TaskDto } from '../../core/models/api.models';
import { TASK_STATUSES, TaskStatus } from '../../core/models/work.models';
import { dueLabel } from '../../core/util/dates';
import { PriorityIndicatorComponent } from '../../shared/ui/badges/status-badge';
import { IconComponent } from '../../shared/ui/icon/icon';

type Board = Record<TaskStatus, TaskDto[]>;

/**
 * Kanban board. Dragging a card to another column emits `statusChange`; the parent persists it
 * and reloads on failure. Each card also has a status <select> as a keyboard/touch-friendly alternative.
 */
@Component({
  selector: 'app-task-board',
  imports: [CdkDropListGroup, CdkDropList, CdkDrag, CdkDragPlaceholder, PriorityIndicatorComponent, IconComponent],
  template: `
    <div class="board" cdkDropListGroup>
      @for (col of columns; track col.value) {
        <section class="column" [attr.aria-label]="col.label">
          <header>
            <span class="dot" [class]="'dot ' + col.value"></span>
            <h3>{{ col.label }}</h3>
            <span class="count">{{ board()[col.value].length }}</span>
            <button type="button" class="icon-btn add" [attr.aria-label]="'Add task to ' + col.label" (click)="add.emit(col.value)">
              <app-icon name="plus" [size]="16" />
            </button>
          </header>

          <div class="list" cdkDropList [cdkDropListData]="board()[col.value]" (cdkDropListDropped)="drop($event, col.value)">
            @for (t of board()[col.value]; track t.id) {
              <article class="kcard" cdkDrag [cdkDragData]="t" [class.overdue]="t.isOverdue">
                <button type="button" class="title" (click)="open.emit(t)">{{ t.title }}</button>
                @if (t.categoryName || t.tags.length) {
                  <div class="meta">
                    @if (t.categoryName) { <span class="chip accent">{{ t.categoryName }}</span> }
                    @for (tag of t.tags.slice(0, 2); track tag) { <span class="chip">#{{ tag }}</span> }
                  </div>
                }
                <footer>
                  <app-priority-indicator [priority]="t.priority" />
                  <span [class]="'due ' + due(t).tone">{{ due(t).text }}</span>
                </footer>
                <select class="mini-select move" [attr.aria-label]="'Move ' + t.title" [value]="t.status"
                        (change)="move($event, t)">
                  @for (s of columns; track s.value) { <option [value]="s.value" [selected]="s.value === t.status">{{ s.label }}</option> }
                </select>
                <div class="ghost" *cdkDragPlaceholder></div>
              </article>
            } @empty {
              <p class="empty">Drop tasks here</p>
            }
          </div>
        </section>
      }
    </div>
  `,
  styleUrl: './task-board.scss',
})
export class TaskBoardComponent {
  readonly tasks = input.required<TaskDto[]>();
  readonly open = output<TaskDto>();
  readonly add = output<TaskStatus>();
  readonly statusChange = output<{ task: TaskDto; status: TaskStatus }>();

  protected readonly columns = TASK_STATUSES;
  protected readonly board = signal<Board>({ NotStarted: [], InProgress: [], Blocked: [], Completed: [] });
  protected due = (t: TaskDto) => dueLabel(t.dueDate, t.status === 'Completed');

  constructor() {
    // Rebuild the (mutable) column arrays whenever the source list changes.
    effect(() => {
      const b: Board = { NotStarted: [], InProgress: [], Blocked: [], Completed: [] };
      for (const t of this.tasks()) b[t.status].push(t);
      this.board.set(b);
    });
  }

  protected drop(ev: CdkDragDrop<TaskDto[]>, target: TaskStatus) {
    if (ev.previousContainer === ev.container) {
      moveItemInArray(ev.container.data, ev.previousIndex, ev.currentIndex);
    } else {
      const task = ev.item.data as TaskDto;
      transferArrayItem(ev.previousContainer.data, ev.container.data, ev.previousIndex, ev.currentIndex);
      this.board.update(b => ({ ...b }));
      this.statusChange.emit({ task, status: target });
    }
  }

  protected move(e: Event, task: TaskDto) {
    const status = (e.target as HTMLSelectElement).value as TaskStatus;
    if (status !== task.status) this.statusChange.emit({ task, status });
  }
}
