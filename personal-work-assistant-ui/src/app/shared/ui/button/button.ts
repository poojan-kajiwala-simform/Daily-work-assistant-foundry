import { Component, computed, input } from '@angular/core';

export type ButtonVariant = 'primary' | 'secondary' | 'ghost' | 'danger';

/** Usage: <button appButton variant="primary" [loading]="saving()">Save</button> */
@Component({
  selector: 'button[appButton]',
  template: `
    @if (loading()) { <span class="spinner" aria-hidden="true"></span> }
    <ng-content />
  `,
  styleUrl: './button.scss',
  host: {
    '[class]': 'classes()',
    '[attr.aria-busy]': 'loading() || null',
    '[disabled]': 'loading() || disabled()',
    '[attr.type]': 'type()',
  },
})
export class ButtonComponent {
  readonly variant = input<ButtonVariant>('secondary');
  readonly size = input<'sm' | 'md'>('md');
  readonly loading = input(false);
  readonly disabled = input(false);
  readonly type = input<'button' | 'submit'>('button');
  protected readonly classes = computed(() => `app-btn app-btn--${this.variant()} app-btn--${this.size()}`);
}
