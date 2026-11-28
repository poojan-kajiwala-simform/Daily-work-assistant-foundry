import { Component, ElementRef, HostListener, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { LookupApi } from '../core/api/work-api';
import { SearchResult } from '../core/models/api.models';
import { formatDate } from '../core/util/dates';
import { IconComponent } from '../shared/ui/icon/icon';

/** Global search across tasks, notes and blockers (substring match on saved data). */
@Component({
  selector: 'app-header-search',
  imports: [IconComponent],
  template: `
    <div class="wrap" role="search">
      <app-icon name="search" [size]="16" />
      <input type="search" placeholder="Search tasks, notes, blockers…  ( / )" aria-label="Global search"
             autocomplete="off" [value]="term()" (input)="onInput($any($event.target).value)" (focus)="open.set(true)"
             (keydown.escape)="open.set(false)" />

      @if (open() && term().trim().length >= 2) {
        <div class="panel surface" role="listbox">
          @if (result(); as r) {
            @if (!r.tasks.length && !r.notes.length && !r.blockers.length) { <p class="none">No results for “{{ term().trim() }}”.</p> }
            @if (r.tasks.length) {
              <h4>Tasks</h4>
              @for (t of r.tasks; track t.id) { <button type="button" role="option" (click)="go('/tasks', { task: t.id })"><app-icon name="tasks" [size]="15" />{{ t.title }}</button> }
            }
            @if (r.notes.length) {
              <h4>Notes</h4>
              @for (n of r.notes; track n.id) { <button type="button" role="option" (click)="go('/notes', { note: n.id })"><app-icon name="notes" [size]="15" /><span class="txt">{{ n.excerpt }}</span><small>{{ d(n.noteDate) }}</small></button> }
            }
            @if (r.blockers.length) {
              <h4>Blockers</h4>
              @for (b of r.blockers; track b.id) { <button type="button" role="option" (click)="go('/blockers', {})"><app-icon name="blockers" [size]="15" />{{ b.title }}</button> }
            }
          } @else { <p class="none">Searching…</p> }
        </div>
      }
    </div>
  `,
  styleUrl: './header-search.scss',
})
export class HeaderSearchComponent {
  private readonly lookup = inject(LookupApi);
  private readonly router = inject(Router);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly term = signal('');
  protected readonly open = signal(false);
  protected readonly result = signal<SearchResult | null>(null);
  protected d = formatDate;
  private timer?: ReturnType<typeof setTimeout>;
  private seq = 0;

  protected onInput(v: string) {
    this.term.set(v);
    this.open.set(true);
    clearTimeout(this.timer);
    this.result.set(null);
    if (v.trim().length < 2) return;
    const mine = ++this.seq;
    this.timer = setTimeout(() => {
      this.lookup.search(v.trim()).subscribe({
        next: r => { if (mine === this.seq) this.result.set(r); },
        error: () => { if (mine === this.seq) this.result.set({ tasks: [], notes: [], blockers: [] }); },
      });
    }, 250);
  }

  protected go(path: string, queryParams: Record<string, unknown>) {
    this.open.set(false);
    this.term.set('');
    this.result.set(null);
    this.router.navigate([path], { queryParams });
  }

  @HostListener('document:click', ['$event'])
  onDocClick(e: Event) { if (!this.host.nativeElement.contains(e.target as Node)) this.open.set(false); }

  /** "/" focuses search (unless typing in a field). */
  @HostListener('document:keydown', ['$event'])
  onKey(e: KeyboardEvent) {
    const t = e.target as HTMLElement;
    if (e.key === '/' && !/^(INPUT|TEXTAREA|SELECT)$/.test(t.tagName) && !t.isContentEditable) {
      e.preventDefault();
      this.host.nativeElement.querySelector('input')?.focus();
    }
  }
}
