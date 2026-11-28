import { Component, forwardRef, input } from '@angular/core';
import { NG_VALUE_ACCESSOR } from '@angular/forms';
import { BaseControl } from './base-control';

@Component({
  selector: 'app-textarea',
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => TextareaComponent), multi: true }],
  template: `
    <div class="field">
      @if (label()) { <label [for]="id">{{ label() }}@if (required()) {<span class="req" aria-hidden="true">*</span>}</label> }
      <textarea class="control" [class.invalid]="errorMessage()" [id]="id" [rows]="rows()"
                [placeholder]="placeholder()" [value]="value() ?? ''" [disabled]="isDisabled()"
                [attr.aria-invalid]="errorMessage() ? true : null" [attr.aria-describedby]="id + '-msg'"
                (input)="update($any($event.target).value)" (blur)="touched()"></textarea>
      <span [id]="id + '-msg'">
        @if (errorMessage(); as e) { <span class="err" role="alert">{{ e }}</span> }
        @else if (hint()) { <span class="hint">{{ hint() }}</span> }
      </span>
    </div>
  `,
  styleUrl: './form-field.scss',
})
export class TextareaComponent extends BaseControl<string> {
  readonly rows = input(4);
}
