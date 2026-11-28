import { Component, inject } from '@angular/core';
import { ToastService } from '../../../core/services/toast.service';
import { IconComponent } from '../icon/icon';

@Component({
  selector: 'app-toast-container',
  imports: [IconComponent],
  template: `
    <div class="stack" role="region" aria-label="Notifications" aria-live="polite">
      @for (t of svc.toasts(); track t.id) {
        <div [class]="'t ' + t.kind" [attr.role]="t.kind === 'error' ? 'alert' : 'status'">
          <app-icon [name]="t.kind === 'success' ? 'success' : t.kind === 'error' ? 'error' : 'info'" />
          <span class="msg">{{ t.message }}</span>
          <button type="button" aria-label="Dismiss" (click)="svc.dismiss(t.id)"><app-icon name="close" [size]="14" /></button>
        </div>
      }
    </div>
  `,
  styles: `
    .stack { position: fixed; right: 1rem; bottom: 1rem; z-index: 2000; display: flex; flex-direction: column; gap: 0.5rem; max-width: min(380px, calc(100vw - 2rem)); }
    .t { display: flex; align-items: flex-start; gap: 0.6rem; padding: 0.7rem 0.8rem; background: var(--c-surface);
      border: 1px solid var(--c-border); border-left-width: 3px; border-radius: var(--radius); box-shadow: var(--shadow-lg); animation: in .18s var(--ease); }
    .msg { flex: 1; font-size: 0.8125rem; padding-top: 1px; }
    button { border: 0; background: transparent; color: var(--c-muted); cursor: pointer; padding: 2px; border-radius: 4px; }
    button:hover { color: var(--c-text); }
    .success { border-left-color: var(--c-success); app-icon:first-child { color: var(--c-success); } }
    .error { border-left-color: var(--c-danger); app-icon:first-child { color: var(--c-danger); } }
    .info { border-left-color: var(--c-info); app-icon:first-child { color: var(--c-info); } }
    @keyframes in { from { opacity: 0; transform: translateY(8px); } }
  `,
})
export class ToastContainerComponent {
  protected readonly svc = inject(ToastService);
}
