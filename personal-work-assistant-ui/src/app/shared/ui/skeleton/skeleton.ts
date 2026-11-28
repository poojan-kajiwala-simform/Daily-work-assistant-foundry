import { Component, input } from '@angular/core';

/** Shimmering placeholder block for loading states. */
@Component({
  selector: 'app-skeleton',
  template: `<span class="sk" [style.width]="width()" [style.height]="height()" aria-hidden="true"></span>`,
  styles: `
    :host { display: block; }
    .sk { display: block; border-radius: var(--radius-sm);
      background: linear-gradient(90deg, #eceff3 25%, #f6f7f9 37%, #eceff3 63%); background-size: 400% 100%;
      animation: shimmer 1.3s ease infinite; }
    @keyframes shimmer { 0% { background-position: 100% 50%; } 100% { background-position: 0 50%; } }
  `,
})
export class SkeletonComponent {
  readonly width = input('100%');
  readonly height = input('16px');
}
