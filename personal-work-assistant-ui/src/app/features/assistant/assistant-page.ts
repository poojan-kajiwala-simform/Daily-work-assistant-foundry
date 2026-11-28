import { AfterViewChecked, Component, ElementRef, computed, inject, signal, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ChatSource } from '../../core/models/ai.models';
import { ChatStore } from '../../core/services/chat.store';
import { SystemService } from '../../core/services/system.service';
import { formatDate } from '../../core/util/dates';
import { renderMarkdown } from '../../core/util/markdown';
import { ButtonComponent } from '../../shared/ui/button/button';
import { IconComponent } from '../../shared/ui/icon/icon';

const SUGGESTIONS = [
  'Show my tasks status wise',
  'What did I work on yesterday?',
  'What tasks are still pending?',
  'Which tasks are in progress?',
  'Show critical tasks',
  'Which tasks are overdue?',
  'What blockers do I currently have?',
  'Summarize my work this week.',
  'What should I focus on tomorrow?',
  'What were my key accomplishments last week?',
];

const MODE_LABELS: Record<string, string> = {
  database: 'From your records',
  semantic: 'Semantic search of your notes',
  keyword: 'Keyword search of your notes',
};

@Component({
  selector: 'app-assistant-page',
  imports: [RouterLink, ButtonComponent, IconComponent],
  templateUrl: './assistant-page.html',
  styleUrl: './assistant-page.scss',
})
export class AssistantPageComponent implements AfterViewChecked {
  protected readonly store = inject(ChatStore);
  protected readonly system = inject(SystemService);

  protected readonly suggestions = SUGGESTIONS;
  protected readonly draft = signal('');
  protected readonly canSend = computed(() => this.draft().trim().length > 0 && !this.store.pending());
  private readonly scroller = viewChild<ElementRef<HTMLElement>>('scroller');
  private lastCount = 0;

  protected d = formatDate;
  protected html = (md: string) => renderMarkdown(md);
  protected modeLabel = (mode: string) => MODE_LABELS[mode] ?? mode;

  ngAfterViewChecked() {
    const count = this.store.messages().length + (this.store.pending() ? 1 : 0);
    if (count !== this.lastCount) {
      this.lastCount = count;
      const el = this.scroller()?.nativeElement;
      if (el) el.scrollTop = el.scrollHeight;
    }
  }

  protected send(text = this.draft()) {
    if (!text.trim() || this.store.pending()) return;
    this.store.ask(text);
    this.draft.set('');
  }

  protected onKey(e: KeyboardEvent) {
    if (e.key === 'Enter' && !e.shiftKey && !e.isComposing) { e.preventDefault(); this.send(); }
  }

  protected link(s: ChatSource): { path: string; params: Record<string, unknown> } {
    switch (s.type) {
      case 'task': return { path: '/tasks', params: { task: s.id } };
      case 'note': return { path: '/notes', params: { note: s.id } };
      case 'blocker': return { path: '/blockers', params: {} };
      case 'summary': return { path: '/daily-summary', params: { date: s.date } };
      default: return { path: '/weekly-reports', params: { date: s.date } };
    }
  }

  protected icon(s: ChatSource) {
    return s.type === 'task' ? 'tasks' : s.type === 'note' ? 'notes' : s.type === 'blocker' ? 'blockers' : 'summary';
  }
}
