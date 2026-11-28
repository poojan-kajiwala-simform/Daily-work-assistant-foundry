import { Component, inject } from '@angular/core';
import { ConfirmService } from '../../../core/services/confirm.service';
import { ButtonComponent } from '../button/button';
import { ModalComponent } from '../modal/modal';

/** Mounted once in the shell; shows whatever ConfirmService.confirm() requested. */
@Component({
  selector: 'app-confirm-host',
  imports: [ModalComponent, ButtonComponent],
  template: `
    @if (svc.pending(); as p) {
      <app-modal [title]="p.title" size="sm" (closed)="svc.settle(false)">
        <p class="mb-0 text-secondary">{{ p.message }}</p>
        <ng-container modal-footer>
          <button appButton variant="secondary" (click)="svc.settle(false)">Cancel</button>
          <button appButton [variant]="p.danger ? 'danger' : 'primary'" (click)="svc.settle(true)">
            {{ p.confirmText ?? 'Confirm' }}
          </button>
        </ng-container>
      </app-modal>
    }
  `,
})
export class ConfirmHostComponent {
  protected readonly svc = inject(ConfirmService);
}
