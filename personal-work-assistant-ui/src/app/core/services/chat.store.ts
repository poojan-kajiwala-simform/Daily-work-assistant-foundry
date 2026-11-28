import { Injectable, inject, signal } from '@angular/core';
import { Subscription } from 'rxjs';
import { AiApi } from '../api/ai-api';
import { ChatAnswer } from '../models/ai.models';

export interface ChatMessage {
  id: number;
  role: 'user' | 'assistant';
  text: string;
  answer?: ChatAnswer;
  error?: boolean;
}

/** Conversation state lives here (not in the page) so it survives navigating between modules. Each question is answered independently. */
@Injectable({ providedIn: 'root' })
export class ChatStore {
  private readonly api = inject(AiApi);
  private nextId = 1;
  private sub?: Subscription;

  readonly messages = signal<ChatMessage[]>([]);
  readonly pending = signal(false);

  ask(question: string) {
    const q = question.trim();
    if (!q || this.pending()) return;
    this.messages.update(m => [...m, { id: this.nextId++, role: 'user', text: q }]);
    this.pending.set(true);
    this.sub = this.api.ask(q).subscribe({
      next: a => {
        this.messages.update(m => [...m, { id: this.nextId++, role: 'assistant', text: a.answer, answer: a }]);
        this.pending.set(false);
      },
      error: err => {
        const detail = err?.error?.detail ?? err?.error?.title ?? 'Something went wrong while answering.';
        this.messages.update(m => [...m, { id: this.nextId++, role: 'assistant', text: detail, error: true }]);
        this.pending.set(false);
      },
    });
  }

  cancel() {
    this.sub?.unsubscribe();
    this.pending.set(false);
    this.messages.update(m => [...m, { id: this.nextId++, role: 'assistant', text: 'Stopped.', error: true }]);
  }

  clear() { this.sub?.unsubscribe(); this.pending.set(false); this.messages.set([]); }
}
