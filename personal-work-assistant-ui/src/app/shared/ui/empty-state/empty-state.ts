import { Component, input } from '@angular/core';
import { IconComponent, IconName } from '../icon/icon';

/** Empty/placeholder state. Project an action button as content: <app-empty-state ...><button appButton>..</button></app-empty-state> */
@Component({
  selector: 'app-empty-state',
  imports: [IconComponent],
  template: `
    <div class="empty">
      <div class="ico"><app-icon [name]="icon()" [size]="22" /></div>
      <h3>{{ title() }}</h3>
      @if (description()) { <p>{{ description() }}</p> }
      <div class="actions"><ng-content /></div>
    </div>
  `,
  styles: `
    .empty { display: flex; flex-direction: column; align-items: center; text-align: center; padding: 2.5rem 1.5rem; }
    .ico { width: 48px; height: 48px; border-radius: 12px; background: var(--c-accent-soft); color: var(--c-accent);
      display: flex; align-items: center; justify-content: center; margin-bottom: 0.85rem; }
    h3 { margin: 0 0 0.25rem; }
    p { margin: 0 0 0.5rem; color: var(--c-muted); max-width: 42ch; }
    .actions:empty { display: none; }
    .actions { margin-top: 0.5rem; display: flex; gap: 0.5rem; }
  `,
})
export class EmptyStateComponent {
  readonly icon = input<IconName>('inbox');
  readonly title = input.required<string>();
  readonly description = input('');
}
