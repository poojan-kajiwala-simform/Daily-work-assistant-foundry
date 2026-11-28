import '../../../testing/dialog-polyfill';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ExtractedTask, ExtractionDraft } from '../../core/models/ai.models';
import { NoteDto } from '../../core/models/api.models';
import { ToastService } from '../../core/services/toast.service';
import { DEFAULT_PRIORITY, ExtractionReviewModalComponent, toEditableTask, toSaveTask } from './extraction-review-modal';

const note: NoteDto = { id: 7, content: 'Finished the API. Discuss it tomorrow.', noteDate: '2026-11-28', tasks: [], createdAt: '2026-11-28T10:00:00Z', updatedAt: '2026-11-28T10:00:00Z' };

const task = (over: Partial<ExtractedTask>): ExtractedTask => ({
  title: 'Complete API integration', description: null, status: 'Completed', priority: null, dueDate: null, dependsOn: null,
  evidence: 'Finished the API.', kind: 'action', possibleDuplicateOfTaskId: null, possibleDuplicateTitle: null, ...over,
});

const draft = (tasks: ExtractedTask[], blockers: ExtractionDraft['blockers'] = []): ExtractionDraft =>
  ({ noteId: 7, tasks, blockers, warnings: [], model: 'qwen2.5-1.5b' });

describe('extraction helpers', () => {
  it('keeps unknown priority empty in the editor and only applies the documented default when saving', () => {
    const editable = toEditableTask(task({ priority: null }));
    expect(editable.priority).toBe('');
    expect(toSaveTask(editable).priority).toBe(DEFAULT_PRIORITY);
  });

  it('preserves a priority the note stated', () => {
    expect(toSaveTask(toEditableTask(task({ priority: 'Critical' }))).priority).toBe('Critical');
  });

  it('starts possible duplicates unchecked so the user decides', () => {
    expect(toEditableTask(task({ possibleDuplicateOfTaskId: 3, possibleDuplicateTitle: 'Complete API integration' })).include).toBe(false);
    expect(toEditableTask(task({})).include).toBe(true);
  });

  it('maps edits to a save request without inventing optional fields', () => {
    const e = toEditableTask(task({}));
    e.title = '  Edited title  ';
    e.dueDate = '2026-12-01';
    const body = toSaveTask(e);

    expect(body).toMatchObject({ title: 'Edited title', dueDate: '2026-12-01', description: null, tags: [], categoryName: null, dependsOnTaskId: null });
  });
});

describe('ExtractionReviewModalComponent', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => http.verify());

  async function open() {
    const fixture = TestBed.createComponent(ExtractionReviewModalComponent);
    fixture.componentRef.setInput('note', note);
    fixture.detectChanges();
    await fixture.whenStable();
    return fixture;
  }

  it('shows a loading state, then the review screen, and saves nothing until confirmed', async () => {
    const fixture = await open();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('The local model is reading your note');

    http.expectOne('/api/notes/7/extract').flush(draft([task({}), task({ title: 'Discuss it', status: 'NotStarted', dueDate: '2026-11-29', kind: 'followUp' })]));
    await fixture.whenStable();
    fixture.detectChanges();

    expect(el.textContent).toContain('Tasks (2 of 2 selected)');
    expect(el.textContent).toContain("doesn't state a priority");   // tells the user priority is a default, not AI's guess
    expect(el.textContent).toContain('Follow-up');
    http.expectNone('/api/notes/7/extract/confirm');
  });

  it('confirms only the ticked items with the user\'s edits', async () => {
    const fixture = await open();
    http.expectOne('/api/notes/7/extract').flush(draft(
      [task({}), task({ title: 'Unwanted', priority: 'High' })],
      [{ title: 'Waiting on QA', description: null, evidence: 'QA' }]));
    await fixture.whenStable();
    fixture.detectChanges();

    const boxes = (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLInputElement>('input[type=checkbox]');
    boxes[1].click(); // untick "Unwanted"
    fixture.detectChanges();
    const titleInput = (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>('input.title')!;
    titleInput.value = 'My edited title';
    titleInput.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    const confirmButton = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent?.includes('Create'))!;
    expect(confirmButton.textContent).toContain('Create 1 task and 1 blocker');
    confirmButton.click();

    const req = http.expectOne('/api/notes/7/extract/confirm');
    expect(req.request.body.tasks).toHaveLength(1);
    expect(req.request.body.tasks[0]).toMatchObject({ title: 'My edited title', priority: 'Medium', status: 'Completed' });
    expect(req.request.body.blockers[0]).toMatchObject({ title: 'Waiting on QA', status: 'Open', identifiedOn: '2026-11-28' });
    req.flush({ tasks: [{}], blockers: [{}] });
    expect(TestBed.inject(ToastService).toasts()[0].message).toContain('Created 1 task and 1 blocker');
  });

  it('shows the server message when the local model is unavailable and lets the user retry', async () => {
    const fixture = await open();
    http.expectOne('/api/notes/7/extract').flush({ title: 'Local AI is unavailable', detail: 'Local AI is not running. Start it from Settings.' }, { status: 503, statusText: 'Service Unavailable' });
    await fixture.whenStable();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Local AI is not running');
    Array.from(el.querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent?.includes('Try again'))!.click();
    http.expectOne('/api/notes/7/extract'); // retried
    http.match(() => true);
  });

  it('cancelling aborts the in-flight request', async () => {
    const fixture = await open();
    const req = http.expectOne('/api/notes/7/extract');
    const closed = vi.fn();
    fixture.componentInstance.closed.subscribe(closed);

    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('footer button')!.click();

    expect(req.cancelled).toBe(true);
    expect(closed).toHaveBeenCalled();
  });
});
