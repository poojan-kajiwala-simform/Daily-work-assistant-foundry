import { Component, forwardRef, input } from '@angular/core';
import { NG_VALUE_ACCESSOR } from '@angular/forms';
import { BaseControl } from './base-control';

@Component({
  selector: 'app-input',
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => TextInputComponent), multi: true }],
  template: `
    <div class="field">
      @if (label()) { <label [for]="id">{{ label() }}@if (required()) {<span class="req" aria-hidden="true">*</span>}</label> }
      <input class="control" [class.invalid]="errorMessage()" [id]="id" [type]="type()"
             [placeholder]="placeholder()" [attr.list]="list() || null" [value]="value() ?? ''" [disabled]="isDisabled()"
             [attr.aria-invalid]="errorMessage() ? true : null" [attr.aria-describedby]="id + '-msg'"
             (input)="update($any($event.target).value)" (blur)="touched()" />
      <span [id]="id + '-msg'">
        @if (errorMessage(); as e) { <span class="err" role="alert">{{ e }}</span> }
        @else if (hint()) { <span class="hint">{{ hint() }}</span> }
      </span>
    </div>
  `,
  styleUrl: './form-field.scss',
})
export class TextInputComponent extends BaseControl<string> {
  readonly type = input<'text' | 'date' | 'email' | 'search' | 'number'>('text');
  /** id of a <datalist> providing suggestions */
  readonly list = input('');
}
