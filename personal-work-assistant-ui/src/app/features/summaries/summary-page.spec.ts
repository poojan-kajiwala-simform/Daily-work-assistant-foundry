import '../../../testing/dialog-polyfill';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { SystemService } from '../../core/services/system.service';
import { todayIso } from '../../core/util/dates';
import { SummaryPageComponent } from './summary-page';

const MD = '# End-of-Day Summary\n\n## 1. Work completed\n\n- Ship it\n\n## 2. Work in progress\n\nNo information recorded.';

describe('SummaryPageComponent (daily)', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { snapshot: { data: { kind: 'daily' } }, queryParamMap: { pipe: () => ({ subscribe: () => ({ unsubscribe() {} }) }) } } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    TestBed.inject(SystemService).ai.set({ state: 'Available', message: 'Ready', chatModel: 'm', embeddingModel: null, progressPercent: null, embeddingsAvailable: false });
  });
  afterEach(() => http.verify());

  async function render(saved: unknown | null = null) {
    const fixture = TestBed.createComponent(SummaryPageComponent);
    fixture.detectChanges();
    const req = http.expectOne(`/api/summaries/daily/${todayIso()}`);
    saved ? req.flush(saved) : req.flush(null, { status: 404, statusText: 'Not Found' });
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture;
  }

  const button = (root: HTMLElement, text: string) =>
    Array.from(root.querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent?.trim().includes(text))!;

  it('offers to generate when nothing is saved and treats the 404 as "no summary yet", not an error', async () => {
    const fixture = await render();
    const el = fixture.nativeElement as HTMLElement;

    expect(el.textContent).toContain('No end-of-day summary for this day yet');
    expect(button(el, 'Generate')).toBeDefined();
    expect(TestBed.inject(SystemService).apiReachable()).not.toBe(false);
  });

  it('generates a draft, marks it unsaved, and saves exactly what is in the editor', async () => {
    const fixture = await render();
    const el = fixture.nativeElement as HTMLElement;

    button(el, 'Generate').click();
    http.expectOne(`/api/summaries/daily/${todayIso()}/generate`).flush({
      markdown: MD, model: 'qwen2.5-1.5b', generatedAt: '2026-11-28T10:00:00Z', from: todayIso(), to: todayIso(),
      sources: [{ type: 'task', id: 5, title: 'Ship it', date: null }],
    });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(el.textContent).toContain('Unsaved changes');
    expect(el.textContent).toContain('Based on 1 record');
    expect(el.querySelector('article.md h2')?.textContent).toBe('1. Work completed');

    button(el, 'Save').click();
    const save = http.expectOne(`/api/summaries/daily/${todayIso()}`);
    expect(save.request.method).toBe('PUT');
    expect(save.request.body).toEqual({ content: MD, model: 'qwen2.5-1.5b' });
    save.flush({ date: todayIso(), content: MD, model: 'qwen2.5-1.5b', updatedAt: '2026-11-28T10:01:00Z' });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(el.textContent).not.toContain('Unsaved changes');
    expect(el.textContent).toContain('Saved');
  });

  it('lets the user edit the generated text before saving', async () => {
    const fixture = await render({ date: todayIso(), content: MD, model: null, updatedAt: '2026-11-28T10:00:00Z' });
    const el = fixture.nativeElement as HTMLElement;

    button(el, 'Edit').click();
    fixture.detectChanges();
    const editor = el.querySelector<HTMLTextAreaElement>('textarea.editor')!;
    editor.value = MD + '\n\n## 3. Extra\n\n- my own note';
    editor.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    expect(el.textContent).toContain('Unsaved changes');
    button(el, 'Save').click();
    expect(http.expectOne(`/api/summaries/daily/${todayIso()}`).request.body.content).toContain('my own note');
  });

  it('disables generation with an explanation when local AI is not available, but manual writing stays possible', async () => {
    TestBed.inject(SystemService).ai.set({ state: 'Unavailable', message: 'off', chatModel: null, embeddingModel: null, progressPercent: null, embeddingsAvailable: false });
    const fixture = await render();
    const el = fixture.nativeElement as HTMLElement;

    expect(button(el, 'Generate').disabled).toBe(true);
    expect(el.textContent).toContain('Local AI is off');
    expect(button(el, 'Write manually')).toBeDefined();
  });
});
