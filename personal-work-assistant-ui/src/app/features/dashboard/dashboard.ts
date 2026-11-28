import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ChartConfiguration } from 'chart.js';
import { DashboardApi } from '../../core/api/work-api';
import { DashboardDto } from '../../core/models/api.models';
import { TASK_STATUSES } from '../../core/models/work.models';
import { AppEvents } from '../../core/services/app-events.service';
import { InsightStore } from '../../core/services/insight.store';
import { SystemService } from '../../core/services/system.service';
import { PrioritizeModalComponent } from '../tasks/prioritize-modal';
import { dueLabel, formatDate, formatDateTime, greeting, parseIso } from '../../core/util/dates';
import { PriorityIndicatorComponent, StatusBadgeComponent } from '../../shared/ui/badges/status-badge';
import { ButtonComponent } from '../../shared/ui/button/button';
import { ChartComponent, cssVar } from '../../shared/ui/chart/chart';
import { EmptyStateComponent } from '../../shared/ui/empty-state/empty-state';
import { IconComponent } from '../../shared/ui/icon/icon';
import { SkeletonComponent } from '../../shared/ui/skeleton/skeleton';

@Component({
  selector: 'app-dashboard',
  imports: [RouterLink, ButtonComponent, ChartComponent, EmptyStateComponent, IconComponent, SkeletonComponent,
    PriorityIndicatorComponent, StatusBadgeComponent, PrioritizeModalComponent],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
})
export class DashboardComponent {
  private readonly api = inject(DashboardApi);
  private readonly events = inject(AppEvents);

  protected readonly insight = inject(InsightStore);
  protected readonly system = inject(SystemService);
  protected readonly showRanking = signal(false);
  protected readonly data = signal<DashboardDto | null>(null);
  protected readonly failed = signal(false);

  protected readonly greeting = greeting();
  protected readonly today = new Intl.DateTimeFormat(undefined, { weekday: 'long', year: 'numeric', month: 'long', day: 'numeric' }).format(new Date());
  protected d = formatDate;
  protected dt = formatDateTime;
  protected due = (t: { dueDate: string | null; status: string }) => dueLabel(t.dueDate, t.status === 'Completed');
  protected newTask = () => this.events.openQuickAdd('task');
  protected newNote = () => this.events.openQuickAdd('note');

  protected readonly statCards = computed(() => {
    const s = this.data()?.stats;
    if (!s) return [];
    return [
      { label: 'Total tasks', value: s.total, link: '/tasks', params: {}, tone: '' },
      { label: 'Completed', value: s.completed, link: '/tasks', params: {}, tone: 'good' },
      { label: 'Pending', value: s.pending, link: '/tasks', params: {}, tone: '' },
      { label: 'Overdue', value: s.overdue, link: '/tasks', params: { view: 'Overdue' }, tone: s.overdue ? 'bad' : '' },
      { label: 'High priority', value: s.highPriority, link: '/tasks', params: {}, tone: s.highPriority ? 'warn' : '' },
      { label: 'Due today', value: s.dueToday, link: '/tasks', params: { view: 'Today' }, tone: '' },
      { label: 'Open blockers', value: s.openBlockers, link: '/blockers', params: {}, tone: s.openBlockers ? 'bad' : '' },
    ];
  });

  protected readonly completionPct = computed(() => {
    const s = this.data()?.stats;
    return s && s.total ? Math.round((s.completed / s.total) * 100) : 0;
  });

  protected readonly weeklyChart = computed<ChartConfiguration | null>(() => {
    const w = this.data()?.weeklyCompletion;
    if (!w) return null;
    return {
      type: 'bar',
      data: {
        labels: w.map(x => new Intl.DateTimeFormat(undefined, { weekday: 'short' }).format(parseIso(x.date))),
        datasets: [{ data: w.map(x => x.completed), backgroundColor: cssVar('--c-accent'), borderRadius: 6, maxBarThickness: 28 }],
      },
      options: {
        responsive: true, maintainAspectRatio: false,
        plugins: { legend: { display: false }, tooltip: { callbacks: { label: c => `${c.parsed.y} completed` } } },
        scales: {
          x: { grid: { display: false }, ticks: { color: cssVar('--c-muted') } },
          y: { beginAtZero: true, ticks: { precision: 0, color: cssVar('--c-muted') }, grid: { color: cssVar('--c-border') } },
        },
      },
    };
  });

  protected readonly statusChart = computed<ChartConfiguration | null>(() => {
    const dist = this.data()?.statusDistribution;
    if (!dist || dist.every(x => x.count === 0)) return null;
    const colors: Record<string, string> = {
      NotStarted: '#98a2b3', InProgress: cssVar('--c-info'), Blocked: cssVar('--c-danger'), Completed: cssVar('--c-accent'),
    };
    return {
      type: 'doughnut',
      data: {
        labels: dist.map(x => TASK_STATUSES.find(s => s.value === x.status)!.label),
        datasets: [{ data: dist.map(x => x.count), backgroundColor: dist.map(x => colors[x.status]), borderWidth: 2, borderColor: '#fff' }],
      },
      options: {
        responsive: true, maintainAspectRatio: false, cutout: '68%',
        plugins: { legend: { position: 'bottom', labels: { usePointStyle: true, boxWidth: 8, color: cssVar('--c-text-2') } } },
      },
    };
  });

  protected readonly weeklyTotal = computed(() => (this.data()?.weeklyCompletion ?? []).reduce((a, b) => a + b.completed, 0));

  constructor() {
    effect(() => {
      this.events.version();
      untracked(() => this.api.get().subscribe({
        next: d => { this.data.set(d); this.failed.set(false); },
        error: () => this.failed.set(true),
      }));
    });
  }

  protected activityText(a: { field: string; oldValue: string | null; newValue: string | null }): string {
    if (a.field === 'Created') return 'created';
    const label = (v: string | null) => (v && TASK_STATUSES.find(s => s.value === v)?.label) || v || '—';
    return a.field === 'Status' ? `moved ${label(a.oldValue)} → ${label(a.newValue)}`
      : `${a.field.toLowerCase()} ${a.oldValue ?? '—'} → ${a.newValue ?? '—'}`;
  }

  protected retry() { this.events.changed(); }
}
