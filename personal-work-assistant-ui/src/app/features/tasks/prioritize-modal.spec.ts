import '../../../testing/dialog-polyfill';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { PrioritizationResult } from '../../core/models/ai.models';
import { PrioritizeModalComponent } from './prioritize-modal';

const result: PrioritizationResult = {
  model: 'qwen2.5-1.5b', generatedAt: '2026-11-28T10:00:00Z', dailyFocus: 'Finish the overdue report.',
  recommendations: [
    { rank: 1, taskId: 10, title: 'Overdue report', reason: 'It is overdue.', riskOfDelay: 'Stakeholders wait.', currentPriority: 'Low', suggestedPriority: 'High', facts: ['Overdue by 2 days'], aiRanked: true },
    { rank: 2, taskId: 11, title: 'Cleanup', reason: 'Ordered by score.', riskOfDelay: null, currentPriority: 'Low', suggestedPriority: null, facts: ['No due date'], aiRanked: false },
  ],
};

describe('PrioritizeModalComponent', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => http.verify());

  async function render() {
    const fixture = TestBed.createComponent(PrioritizeModalComponent);
    fixture.detectChanges();
    http.expectOne('/api/ai/prioritize').flush(result);
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture;
  }

  const button = (root: HTMLElement, text: string) =>
    Array.from(root.querySelectorAll<HTMLButtonElement>('button')).find(b => b.textContent?.trim().includes(text));

  it('shows the focus, the ranked tasks with their database facts, and which ones the AI did not rank', async () => {
    const fixture = await render();
    const text = (fixture.nativeElement as HTMLElement).textContent!;

    expect(text).toContain('Finish the overdue report.');
    expect(text).toContain('Overdue by 2 days');
    expect(text).toContain('Risk of delay');
    expect(text).toContain('Baseline order');
  });

  it('changes nothing until the user accepts a suggestion and applies it', async () => {
    const fixture = await render();
    const el = fixture.nativeElement as HTMLElement;
    expect(button(el, 'Apply')).toBeUndefined();

    button(el, 'Accept')!.click();
    fixture.detectChanges();
    expect(button(el, 'Apply 1 accepted change')).toBeDefined();
    button(el, 'Apply 1 accepted change')!.click();

    const req = http.expectOne('/api/ai/prioritize/apply');
    expect(req.request.body).toEqual({ changes: [{ taskId: 10, priority: 'High' }] });
    req.flush([]);
  });

  it('rejecting a suggestion leaves it out of the applied changes', async () => {
    const fixture = await render();
    const el = fixture.nativeElement as HTMLElement;

    button(el, 'Accept')!.click();
    fixture.detectChanges();
    button(el, 'Reject')!.click(); // switching the decision to rejected
    fixture.detectChanges();

    expect(button(el, 'Apply')).toBeUndefined();
  });
});
