import { Component, ElementRef, HostListener, inject, signal } from '@angular/core';
import { AppEvents, QuickAddKind } from '../core/services/app-events.service';
import { IconComponent, IconName } from '../shared/ui/icon/icon';

@Component({
  selector: 'app-quick-add-menu',
  imports: [IconComponent],
  template: `
    <div class="wrap">
      <button type="button" class="trigger" aria-haspopup="menu" [attr.aria-expanded]="open()" (click)="open.set(!open())">
        <app-icon name="plus" [size]="16" /> <span class="lbl">Quick add</span>
      </button>
      @if (open()) {
        <div class="menu surface" role="menu">
          @for (i of items; track i.kind) {
            <button type="button" role="menuitem" (click)="pick(i.kind)"><app-icon [name]="i.icon" [size]="16" /> {{ i.label }}</button>
          }
        </div>
      }
    </div>
  `,
  styles: `
    .wrap { position: relative; }
    .trigger { display: inline-flex; align-items: center; gap: 0.4rem; height: 36px; padding: 0 0.85rem; border: 0; border-radius: var(--radius);
      background: var(--c-accent); color: #fff; font: inherit; font-weight: 550; cursor: pointer; box-shadow: var(--shadow-sm);
      &:hover { background: var(--c-accent-hover); } &:focus-visible { outline: none; box-shadow: 0 0 0 3px var(--c-accent-ring); } }
    .menu { position: absolute; right: 0; top: 42px; z-index: 1100; min-width: 180px; padding: 0.3rem; box-shadow: var(--shadow-lg); }
    .menu button { display: flex; align-items: center; gap: 0.6rem; width: 100%; text-align: left; border: 0; background: transparent; font: inherit;
      color: var(--c-text); padding: 0.5rem 0.6rem; border-radius: var(--radius-sm); cursor: pointer;
      &:hover, &:focus-visible { background: var(--c-accent-soft); outline: none; } }
    @media (max-width: 575.98px) { .lbl { display: none; } .trigger { padding: 0 0.65rem; } }
  `,
})
export class QuickAddMenuComponent {
  private readonly events = inject(AppEvents);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly open = signal(false);
  protected readonly items: { kind: QuickAddKind; label: string; icon: IconName }[] = [
    { kind: 'task', label: 'New task', icon: 'tasks' },
    { kind: 'note', label: 'New note', icon: 'notes' },
    { kind: 'blocker', label: 'New blocker', icon: 'blockers' },
  ];

  protected pick(kind: QuickAddKind) { this.open.set(false); this.events.openQuickAdd(kind); }

  @HostListener('document:click', ['$event'])
  onDocClick(e: Event) { if (!this.host.nativeElement.contains(e.target as Node)) this.open.set(false); }

  @HostListener('document:keydown.escape')
  onEsc() { this.open.set(false); }
}
