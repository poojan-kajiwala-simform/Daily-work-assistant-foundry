import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TaskDto } from '../../core/models/api.models';
import { TasksPageComponent } from './tasks-page';

const task = (over: Partial<TaskDto>): TaskDto => ({
  id: 1, title: 'Write report', description: null, status: 'NotStarted', priority: 'High', startDate: null, dueDate: null,
  completedAt: null, categoryId: null, categoryName: 'Reporting', tags: ['q4'], blockerDescription: null, comments: null,
  dependsOnTaskId: null, dependsOnTaskTitle: null, noteIds: [], isOverdue: false, createdAt: '2026-03-01T10:00:00Z', updatedAt: '2026-03-01T10:00:00Z',
  ...over,
});

describe('TasksPageComponent', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function render() {
    const fixture = TestBed.createComponent(TasksPageComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    return fixture;
  }

  it('loads tasks from the API with the default query and renders them', async () => {
    const fixture = await render();
    const req = http.expectOne(r => r.url === '/api/tasks');
    expect(req.request.params.get('view')).toBe('All');
    expect(req.request.params.get('sort')).toBe('Priority');
    http.expectOne('/api/categories').flush([{ name: 'Reporting', count: 1 }]);
    req.flush([task({ id: 1 }), task({ id: 2, title: 'Fix login bug', status: 'Completed' })]);
    await fixture.whenStable();
    fixture.detectChanges();

    const rows = (fixture.nativeElement as HTMLElement).querySelectorAll('app-task-list .item');
    expect(rows.length).toBe(2);
    expect(rows[0].textContent).toContain('Write report');
    expect(rows[1].classList.contains('done')).toBe(true);
  });

  it('shows an empty state with a call to action when there are no tasks', async () => {
    const fixture = await render();
    http.expectOne(r => r.url === '/api/tasks').flush([]);
    http.expectOne('/api/categories').flush([]);
    await fixture.whenStable();
    fixture.detectChanges();

    const text = (fixture.nativeElement as HTMLElement).textContent!;
    expect(text).toContain('No tasks yet');
  });

  it('reloads with the chosen overdue view', async () => {
    const fixture = await render();
    http.expectOne(r => r.url === '/api/tasks').flush([]);
    http.expectOne('/api/categories').flush([]);
    await fixture.whenStable();
    fixture.detectChanges();

    const tabs = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('[role=tab]'));
    tabs.find(t => t.textContent?.trim() === 'Overdue')!.click();
    fixture.detectChanges();
    await fixture.whenStable();

    const req = http.expectOne(r => r.url === '/api/tasks');
    expect(req.request.params.get('view')).toBe('Overdue');
    req.flush([]);
  });
});
