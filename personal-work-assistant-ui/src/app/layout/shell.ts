import { Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';
import { LayoutService } from '../core/services/layout.service';
import { SystemService } from '../core/services/system.service';
import { AiStatusComponent } from '../shared/ui/ai-status/ai-status';
import { ConfirmHostComponent } from '../shared/ui/confirm-host/confirm-host';
import { IconComponent, IconName } from '../shared/ui/icon/icon';
import { ToastContainerComponent } from '../shared/ui/toast-container/toast-container';

import { HeaderSearchComponent } from './header-search';
import { QuickAddHostComponent } from './quick-add-host';
import { QuickAddMenuComponent } from './quick-add-menu';

interface NavItem { path: string; label: string; icon: IconName; }

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, IconComponent, AiStatusComponent, ToastContainerComponent, ConfirmHostComponent,
    HeaderSearchComponent, QuickAddMenuComponent, QuickAddHostComponent],
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
})
export class ShellComponent implements OnInit {
  protected readonly layout = inject(LayoutService);
  private readonly router = inject(Router);
  private readonly system = inject(SystemService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly title = signal('');

  protected readonly nav: NavItem[] = [
    { path: '/dashboard', label: 'Dashboard', icon: 'dashboard' },
    { path: '/tasks', label: 'My Tasks', icon: 'tasks' },
    { path: '/notes', label: 'Daily Notes', icon: 'notes' },
    { path: '/blockers', label: 'Blockers', icon: 'blockers' },
    { path: '/daily-summary', label: 'Daily Summary', icon: 'summary' },
    { path: '/weekly-reports', label: 'Weekly Reports', icon: 'weekly' },
    { path: '/assistant', label: 'AI Assistant', icon: 'assistant' },
  ];

  ngOnInit() {
    this.system.start();
    this.router.events
      .pipe(filter(e => e instanceof NavigationEnd), takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        let r = this.router.routerState.snapshot.root;
        while (r.firstChild) r = r.firstChild;
        this.title.set((r.data['title'] as string) ?? '');
        this.layout.closeSidebar();
      });
  }
}
