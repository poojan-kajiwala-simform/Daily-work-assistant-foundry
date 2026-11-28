import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { NotesApi } from '../core/api/work-api';
import { AppEvents } from '../core/services/app-events.service';
import { ToastService } from '../core/services/toast.service';
import { BlockerFormModalComponent } from '../features/blockers/blocker-form-modal';
import { TaskFormModalComponent } from '../features/tasks/task-form-modal';
import { ButtonComponent } from '../shared/ui/button/button';
import { ModalComponent } from '../shared/ui/modal/modal';

/** Mounted once in the shell. Opens the requested creation dialog from anywhere (header menu, dashboard, empty states). */
@Component({
  selector: 'app-quick-add-host',
  imports: [FormsModule, TaskFormModalComponent, BlockerFormModalComponent, ModalComponent, ButtonComponent],
  template: `
    @switch (events.quickAdd()) {
      @case ('task') { <app-task-form-modal (closed)="events.closeQuickAdd()" /> }
      @case ('blocker') { <app-blocker-form-modal (closed)="events.closeQuickAdd()" /> }
      @case ('note') {
        <app-modal title="Quick note" size="md" (closed)="close()">
          <label class="small fw-semibold mb-1" for="qn">What's on your mind?</label>
          <textarea id="qn" class="form-control" rows="7" placeholder="Today I completed… still pending… need to discuss…"
                    [(ngModel)]="content" (keydown.control.enter)="save()" (keydown.meta.enter)="save()"></textarea>
          <p class="small text-muted-2 mt-2 mb-0">Saved as today's note. Press Ctrl+Enter to save.</p>
          <ng-container modal-footer>
            <button appButton (click)="close()">Cancel</button>
            <button appButton variant="primary" [loading]="saving()" [disabled]="!content.trim()" (click)="save()">Save note</button>
          </ng-container>
        </app-modal>
      }
    }
  `,
})
export class QuickAddHostComponent {
  protected readonly events = inject(AppEvents);
  private readonly notes = inject(NotesApi);
  private readonly toast = inject(ToastService);

  protected content = '';
  protected readonly saving = signal(false);

  protected close() { this.content = ''; this.events.closeQuickAdd(); }

  protected save() {
    if (!this.content.trim() || this.saving()) return;
    this.saving.set(true);
    this.notes.create({ content: this.content, noteDate: null, taskIds: [] }).subscribe({
      next: () => { this.saving.set(false); this.toast.success('Note saved'); this.events.changed(); this.close(); },
      error: () => this.saving.set(false),
    });
  }
}
