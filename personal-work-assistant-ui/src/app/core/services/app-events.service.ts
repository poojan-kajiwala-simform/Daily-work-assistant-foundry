import { Injectable, signal } from '@angular/core';

export type QuickAddKind = 'task' | 'note' | 'blocker';

/**
 * Cross-component coordination without tight coupling:
 *  - `version` bumps whenever data was created/changed (pages reload via effect()).
 *  - `quickAdd` asks the shell to open a creation dialog from anywhere (header, empty states).
 */
@Injectable({ providedIn: 'root' })
export class AppEvents {
  readonly version = signal(0);
  readonly quickAdd = signal<QuickAddKind | null>(null);

  changed() { this.version.update(v => v + 1); }
  openQuickAdd(kind: QuickAddKind) { this.quickAdd.set(kind); }
  closeQuickAdd() { this.quickAdd.set(null); }
}
