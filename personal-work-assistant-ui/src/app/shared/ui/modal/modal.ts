import { AfterViewInit, Component, ElementRef, OnDestroy, input, output, viewChild } from '@angular/core';
import { IconComponent } from '../icon/icon';

/**
 * Modal built on the native <dialog> element (focus trap, Esc handling, inert background for free).
 * Render it conditionally: `@if (open()) { <app-modal title="..." (closed)="open.set(false)">...</app-modal> }`
 */
@Component({
  selector: 'app-modal',
  imports: [IconComponent],
  template: `
    <dialog #dlg [class]="'size-' + size()" [attr.aria-labelledby]="'modal-title'"
            (cancel)="$event.preventDefault(); closed.emit()" (click)="onBackdrop($event)">
      <div class="panel">
        <header>
          <h2 id="modal-title">{{ title() }}</h2>
          <button type="button" class="x" aria-label="Close" (click)="closed.emit()"><app-icon name="close" /></button>
        </header>
        <div class="body"><ng-content /></div>
        <footer><ng-content select="[modal-footer]" /></footer>
      </div>
    </dialog>
  `,
  styleUrl: './modal.scss',
})
export class ModalComponent implements AfterViewInit, OnDestroy {
  readonly title = input.required<string>();
  readonly size = input<'sm' | 'md' | 'lg'>('md');
  readonly closed = output<void>();
  private readonly dlg = viewChild.required<ElementRef<HTMLDialogElement>>('dlg');

  ngAfterViewInit() { this.dlg().nativeElement.showModal(); }
  ngOnDestroy() { this.dlg().nativeElement.close(); }

  protected onBackdrop(e: MouseEvent) {
    if (e.target === this.dlg().nativeElement) this.closed.emit();
  }
}
