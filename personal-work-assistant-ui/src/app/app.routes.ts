import { Routes } from '@angular/router';
import { ShellComponent } from './layout/shell';

export const routes: Routes = [
  {
    path: '',
    component: ShellComponent,
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      { path: 'dashboard', title: 'Dashboard · Work Assistant', data: { title: 'Dashboard' },
        loadComponent: () => import('./features/dashboard/dashboard').then(m => m.DashboardComponent) },
      { path: 'tasks', title: 'My Tasks · Work Assistant', data: { title: 'My Tasks' },
        loadComponent: () => import('./features/tasks/tasks-page').then(m => m.TasksPageComponent) },
      { path: 'notes', title: 'Daily Notes · Work Assistant', data: { title: 'Daily Notes' },
        loadComponent: () => import('./features/notes/notes-page').then(m => m.NotesPageComponent) },
      { path: 'blockers', title: 'Blockers · Work Assistant', data: { title: 'Blockers' },
        loadComponent: () => import('./features/blockers/blockers-page').then(m => m.BlockersPageComponent) },
      { path: 'daily-summary', title: 'Daily Summary · Work Assistant', data: { title: 'Daily Summary', kind: 'daily' },
        loadComponent: () => import('./features/summaries/summary-page').then(m => m.SummaryPageComponent) },
      { path: 'weekly-reports', title: 'Weekly Reports · Work Assistant', data: { title: 'Weekly Reports', kind: 'weekly' },
        loadComponent: () => import('./features/summaries/summary-page').then(m => m.SummaryPageComponent) },
      { path: 'assistant', title: 'AI Assistant · Work Assistant', data: { title: 'AI Assistant' },
        loadComponent: () => import('./features/assistant/assistant-page').then(m => m.AssistantPageComponent) },
      { path: 'settings', title: 'Settings · Work Assistant', data: { title: 'Settings' },
        loadComponent: () => import('./features/settings/settings-page').then(m => m.SettingsPageComponent) },
      { path: '**', redirectTo: 'dashboard' },
    ],
  },
];
