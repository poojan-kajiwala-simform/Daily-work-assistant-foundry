import { Component, forwardRef, input } from '@angular/core';
import { NG_VALUE_ACCESSOR } from '@angular/forms';
import { BaseControl } from './base-control';

export interface SelectOption { value: string | number; label: string; }

@Component({
  selector: 'app-select',
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => SelectComponent), multi: true }],
  template: `
    <div class="field">
      @if (label()) { <label [for]="id">{{ label() }}@if (required()) {<span class="req" aria-hidden="true">*</span>}</label> }
      <select class="control" [class.invalid]="errorMessage()" [id]="id" [disabled]="isDisabled()"
              [attr.aria-invalid]="errorMessage() ? true : null" [attr.aria-describedby]="id + '-msg'"
              (change)="onSelect($any($event.target).value)" (blur)="touched()">
        @if (placeholder()) { <option value="" [selected]="value() == null || value() === ''">{{ placeholder() }}</option> }
        @for (o of options(); track o.value) {
          <option [value]="o.value" [selected]="o.value === value()">{{ o.label }}</option>
        }
      </select>
      <span [id]="id + '-msg'">
        @if (errorMessage(); as e) { <span class="err" role="alert">{{ e }}</span> }
        @else if (hint()) { <span class="hint">{{ hint() }}</span> }
      </span>
    </div>
  `,
  styleUrl: './form-field.scss',
})
export class SelectComponent extends BaseControl<string | number> {
  readonly options = input.required<readonly SelectOption[]>();

  protected onSelect(raw: string) {
    if (raw === '') return this.update(null);
    // Preserve numeric option values (e.g. category ids).
    const match = this.options().find(o => String(o.value) === raw);
    this.update(match ? match.value : raw);
  }
}
