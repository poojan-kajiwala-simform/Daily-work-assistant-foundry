import { Injectable, signal } from '@angular/core';

export interface ConfirmOptions {
  title: string;
  message: string;
  confirmText?: string;
  danger?: boolean;
}

interface PendingConfirm extends ConfirmOptions { resolve: (result: boolean) => void; }

/** Promise-based confirmation dialog. Rendered by <app-confirm-host> in the shell. */
@Injectable({ providedIn: 'root' })
export class ConfirmService {
  readonly pending = signal<PendingConfirm | null>(null);

  confirm(options: ConfirmOptions): Promise<boolean> {
    return new Promise(resolve => this.pending.set({ ...options, resolve }));
  }

  settle(result: boolean) {
    const p = this.pending();
    this.pending.set(null);
    p?.resolve(result);
  }
}
