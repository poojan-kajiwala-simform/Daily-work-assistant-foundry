import { Component, computed, input } from '@angular/core';
import { BlockerStatus, TaskPriority, TaskStatus } from '../../../core/models/work.models';

const LABELS: Record<string, string> = {
  NotStarted: 'Not Started', InProgress: 'In Progress', Blocked: 'Blocked', Completed: 'Completed',
  Open: 'Open', Resolved: 'Resolved',
};
const TONES: Record<string, string> = {
  NotStarted: 'neutral', InProgress: 'info', Blocked: 'danger', Completed: 'success',
  Open: 'danger', Resolved: 'success',
};

/** Pill for task or blocker status. */
@Component({
  selector: 'app-status-badge',
  template: `<span class="badge-pill" [class]="'badge-pill ' + tone()"><span class="dot"></span>{{ label() }}</span>`,
  styleUrl: './badges.scss',
})
export class StatusBadgeComponent {
  readonly status = input.required<TaskStatus | BlockerStatus>();
  // 'InProgress' is shared by tasks and blockers and maps identically.
  protected readonly label = computed(() => LABELS[this.status()] ?? this.status());
  protected readonly tone = computed(() => TONES[this.status()] ?? 'neutral');
}

/** Priority marker: coloured bars plus label (colour is never the only signal). */
@Component({
  selector: 'app-priority-indicator',
  template: `
    <span class="prio" [class]="'prio ' + priority().toLowerCase()" [attr.title]="priority() + ' priority'">
      <span class="bars" aria-hidden="true"><i></i><i></i><i></i><i></i></span>
      @if (showLabel()) { <span class="lbl">{{ priority() }}</span> }
      @else { <span class="visually-hidden">{{ priority() }} priority</span> }
    </span>
  `,
  styleUrl: './badges.scss',
})
export class PriorityIndicatorComponent {
  readonly priority = input.required<TaskPriority>();
  readonly showLabel = input(true);
}
