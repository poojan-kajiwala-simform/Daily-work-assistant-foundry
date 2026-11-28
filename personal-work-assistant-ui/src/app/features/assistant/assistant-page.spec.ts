import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ChatStore } from '../../core/services/chat.store';
import { AssistantPageComponent } from './assistant-page';

describe('AssistantPageComponent', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
  });
  afterEach(() => http.verify());

  async function render() {
    const fixture = TestBed.createComponent(AssistantPageComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    return fixture;
  }

  it('starts with the example questions and sends one when clicked', async () => {
    const fixture = await render();
    const el = fixture.nativeElement as HTMLElement;
    const chips = Array.from(el.querySelectorAll<HTMLButtonElement>('button.suggest'));

    expect(chips.map(c => c.textContent?.trim())).toContain('Which tasks are overdue?');
    chips.find(c => c.textContent?.includes('overdue'))!.click();

    const req = http.expectOne('/api/chat');
    expect(req.request.body).toEqual({ question: 'Which tasks are overdue?' });
    req.flush({ answer: 'You have **1** overdue task: [T4]', sources: [{ type: 'task', id: 4, title: 'Discuss API response', date: '2026-11-26' }], mode: 'database', aiUsed: false, notice: null });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(el.querySelector('.bubble.user')?.textContent).toContain('Which tasks are overdue?');
    expect(el.querySelector('.bubble.bot strong')?.textContent).toBe('1');
    expect(el.querySelector('.mode')?.textContent).toContain('From your records');
    const link = el.querySelector<HTMLAnchorElement>('a.src')!;
    expect(link.textContent).toContain('Discuss API response');
    expect(link.getAttribute('href')).toContain('/tasks?task=4');
  });

  it('shows why an answer is not AI-written and what source type it used', async () => {
    const fixture = await render();
    TestBed.inject(ChatStore).ask('what did I note about zeppelins?');
    http.expectOne('/api/chat').flush({
      answer: 'I found these related entries', sources: [{ type: 'note', id: 9, title: 'Zeppelin plan', date: '2026-11-20' }],
      mode: 'keyword', aiUsed: false, notice: 'The local AI model is not available.',
    });
    await fixture.whenStable();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('.notice')?.textContent).toContain('not available');
    expect(el.querySelector('.mode')?.textContent).toContain('Keyword search');
    expect(el.querySelector<HTMLAnchorElement>('a.src')!.getAttribute('href')).toContain('/notes?note=9');
  });

  it('shows the server error in the conversation instead of failing silently', async () => {
    const fixture = await render();
    TestBed.inject(ChatStore).ask('anything');
    http.expectOne('/api/chat').flush({ title: 'Local AI is unavailable', detail: 'Local AI is not running.' }, { status: 503, statusText: 'x' });
    await fixture.whenStable();
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).querySelector('.msg.err')?.textContent).toContain('Local AI is not running.');
  });

  it('ignores empty input and Enter sends while Shift+Enter does not', async () => {
    const fixture = await render();
    const el = fixture.nativeElement as HTMLElement;
    const box = el.querySelector<HTMLTextAreaElement>('textarea')!;

    box.value = '   ';
    box.dispatchEvent(new Event('input'));
    box.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    http.expectNone('/api/chat');

    box.value = 'hello there';
    box.dispatchEvent(new Event('input'));
    box.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', shiftKey: true }));
    http.expectNone('/api/chat');

    box.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', cancelable: true }));
    http.expectOne('/api/chat').flush({ answer: 'hi', sources: [], mode: 'semantic', aiUsed: true, notice: null });
  });
});
