import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { TaskDto } from '../../core/models/api.models';
import { TaskStatus } from '../../core/models/work.models';
import { TaskBoardComponent } from './task-board';

const task = (id: number, status: TaskStatus, title = `Task ${id}`): TaskDto => ({
  id, title, description: null, status, priority: 'Medium', startDate: null, dueDate: null, completedAt: null,
  categoryId: null, categoryName: null, tags: [], blockerDescription: null, comments: null, dependsOnTaskId: null,
  dependsOnTaskTitle: null, noteIds: [], isOverdue: false, createdAt: '2026-03-01T00:00:00Z', updatedAt: '2026-03-01T00:00:00Z',
});

@Component({
  imports: [TaskBoardComponent],
  template: `<app-task-board [tasks]="tasks()" (statusChange)="moved.push($event)" (add)="added.push($event)" />`,
})
class Host {
  tasks = signal<TaskDto[]>([]);
  moved: { task: TaskDto; status: TaskStatus }[] = [];
  added: TaskStatus[] = [];
}

describe('TaskBoardComponent', () => {
  async function setup(tasks: TaskDto[]) {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.tasks.set(tasks);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture;
  }

  it('places each task in the column matching its status', async () => {
    const fixture = await setup([task(1, 'NotStarted'), task(2, 'InProgress'), task(3, 'InProgress'), task(4, 'Completed')]);
    const cols = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('section.column'));

    expect(cols.length).toBe(4);
    expect(cols.map(c => c.querySelectorAll('article').length)).toEqual([1, 2, 0, 1]); // NotStarted, InProgress, Blocked, Completed
    expect(cols[2].textContent).toContain('Drop tasks here');
  });

  it('emits a status change when a card is moved with its select (keyboard/touch alternative to dragging)', async () => {
    const fixture = await setup([task(7, 'NotStarted', 'Ship it')]);
    const select = (fixture.nativeElement as HTMLElement).querySelector<HTMLSelectElement>('article select')!;

    select.value = 'Blocked';
    select.dispatchEvent(new Event('change'));

    expect(fixture.componentInstance.moved).toEqual([{ task: expect.objectContaining({ id: 7 }), status: 'Blocked' }]);
  });

  it('emits the column status when the add button is used', async () => {
    const fixture = await setup([]);
    const buttons = (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('button.add');
    buttons[2].click(); // Blocked column
    expect(fixture.componentInstance.added).toEqual(['Blocked']);
  });
});
