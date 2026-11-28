import { DestroyRef, Directive, Injector, OnInit, inject, input, signal } from '@angular/core';
import { ControlValueAccessor, NgControl } from '@angular/forms';

let nextId = 0;

/** Shared behaviour for text-like form controls: ControlValueAccessor, label, hint, validation message. */
@Directive()
export abstract class BaseControl<T> implements ControlValueAccessor, OnInit {
  readonly label = input('');
  readonly hint = input('');
  readonly placeholder = input('');
  readonly required = input(false);
  /** Overrides the automatically derived validation message. */
  readonly error = input('');

  protected readonly id = `app-field-${nextId++}`;
  protected readonly value = signal<T | null>(null);
  protected readonly isDisabled = signal(false);
  /** Bumped whenever the bound control's state changes so the message re-evaluates (zoneless-safe). */
  private readonly tick = signal(0);

  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);
  protected ngControl: NgControl | null = null;

  private onChange: (v: T | null) => void = () => {};
  private onTouched: () => void = () => {};

  ngOnInit() {
    this.ngControl = this.injector.get(NgControl, null, { self: true, optional: true } as never);
    this.ngControl?.control?.events.subscribe(() => this.tick.update(n => n + 1));
    // keep reference alive for GC-friendly teardown
    this.destroyRef.onDestroy(() => (this.ngControl = null));
  }

  writeValue(v: T | null): void { this.value.set(v); }
  registerOnChange(fn: (v: T | null) => void): void { this.onChange = fn; }
  registerOnTouched(fn: () => void): void { this.onTouched = fn; }
  setDisabledState(d: boolean): void { this.isDisabled.set(d); }

  protected update(v: T | null) { this.value.set(v); this.onChange(v); }
  protected touched() { this.onTouched(); this.tick.update(n => n + 1); }

  protected errorMessage(): string {
    this.tick();
    if (this.error()) return this.error();
    const c = this.ngControl?.control;
    if (!c || !c.invalid || !(c.touched || c.dirty)) return '';
    const e = c.errors ?? {};
    if (e['required']) return 'This field is required.';
    if (e['maxlength']) return `Maximum ${e['maxlength'].requiredLength} characters.`;
    if (e['minlength']) return `Minimum ${e['minlength'].requiredLength} characters.`;
    if (e['message']) return String(e['message']);
    return 'Please check this value.';
  }
}
