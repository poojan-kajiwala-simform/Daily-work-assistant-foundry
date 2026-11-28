import { Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { TasksApi } from '../../core/api/work-api';
import { LinkedTaskDto, TaskDto } from '../../core/models/api.models';
import { StatusBadgeComponent } from '../../shared/ui/badges/status-badge';
import { ButtonComponent } from '../../shared/ui/button/button';
import { ModalComponent } from '../../shared/ui/modal/modal';

/** Multi-select dialog for linking notes to tasks. */
@Component({
  selector: 'app-task-picker-modal',
  imports: [ModalComponent, ButtonComponent, StatusBadgeComponent],
  template: `
    <app-modal title="Link tasks" size="md" (closed)="closed.emit()">
      <input class="filter" type="search" placeholder="Filter tasks…" aria-label="Filter tasks" (input)="term.set($any($event.target).value)" />
      <ul class="list">
        @for (t of visible(); track t.id) {
          <li>
            <label>
              <input type="checkbox" [checked]="selected().has(t.id)" (change)="toggle(t.id)" />
              <span class="name">{{ t.title }}</span>
              <app-status-badge [status]="t.status" />
            </label>
          </li>
        } @empty { <li class="text-muted-2 p-2">{{ loaded() ? 'No matching tasks.' : 'Loading…' }}</li> }
      </ul>
      <ng-container modal-footer>
        <span class="text-muted-2 me-auto small">{{ selected().size }} selected</span>
        <button appButton (click)="closed.emit()">Cancel</button>
        <button appButton variant="primary" (click)="apply()">Apply</button>
      </ng-container>
    </app-modal>
  `,
  styles: `
    .filter { width: 100%; height: 36px; font: inherit; border: 1px solid var(--c-border-strong); border-radius: var(--radius); padding: 0 0.75rem; margin-bottom: 0.75rem;
      &:focus { outline: none; border-color: var(--c-accent); box-shadow: 0 0 0 3px var(--c-accent-ring); } }
    .list { list-style: none; margin: 0; padding: 0; max-height: 340px; overflow: auto; border: 1px solid var(--c-border); border-radius: var(--radius); }
    li { border-bottom: 1px solid var(--c-border); &:last-child { border: 0; } }
    label { display: flex; align-items: center; gap: 0.6rem; padding: 0.55rem 0.75rem; cursor: pointer; &:hover { background: var(--c-surface-2); } }
    .name { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    input[type=checkbox] { accent-color: var(--c-accent); width: 16px; height: 16px; }
  `,
})
export class TaskPickerModalComponent implements OnInit {
  readonly selectedIds = input<number[]>([]);
  readonly done = output<LinkedTaskDto[]>();
  readonly closed = output<void>();

  private readonly api = inject(TasksApi);
  protected readonly all = signal<TaskDto[]>([]);
  protected readonly loaded = signal(false);
  protected readonly term = signal('');
  protected readonly selected = signal(new Set<number>());
  protected readonly visible = computed(() => {
    const t = this.term().trim().toLowerCase();
    return t ? this.all().filter(x => x.title.toLowerCase().includes(t)) : this.all();
  });

  ngOnInit() {
    this.selected.set(new Set(this.selectedIds()));
    this.api.list({ sort: 'Created' }).subscribe(t => { this.all.set(t); this.loaded.set(true); });
  }

  protected apply() {
    const sel = this.selected();
    this.done.emit(this.all().filter(t => sel.has(t.id)).map(t => ({ id: t.id, title: t.title, status: t.status })));
  }

  protected toggle(id: number) {
    this.selected.update(s => { const n = new Set(s); n.has(id) ? n.delete(id) : n.add(id); return n; });
  }
}
