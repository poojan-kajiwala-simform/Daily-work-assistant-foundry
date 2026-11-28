import { Component, DestroyRef, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { AiApi } from '../../core/api/ai-api';
import { PrioritizationResult, PriorityRecommendation } from '../../core/models/ai.models';
import { AppEvents } from '../../core/services/app-events.service';
import { ToastService } from '../../core/services/toast.service';
import { PriorityIndicatorComponent } from '../../shared/ui/badges/status-badge';
import { ButtonComponent } from '../../shared/ui/button/button';
import { IconComponent } from '../../shared/ui/icon/icon';
import { ModalComponent } from '../../shared/ui/modal/modal';

type Decision = 'accepted' | 'rejected' | undefined;

/**
 * "What should I work on next?" The AI ranks open tasks; priority changes are only suggestions that the user
 * accepts or rejects one by one. Due dates are never changed by AI.
 */
@Component({
  selector: 'app-prioritize-modal',
  imports: [ModalComponent, ButtonComponent, IconComponent, PriorityIndicatorComponent, RouterLink],
  template: `
    <app-modal title="AI task prioritisation" size="lg" (closed)="cancel()">
      @if (loading()) {
        <div class="state"><span class="spin" aria-hidden="true"></span>
          <p class="lead">Ranking your open tasks…</p>
          <p class="hint">The local model weighs priority, due dates, status, blockers and task age.</p></div>
      } @else if (error()) {
        <div class="state"><app-icon name="error" [size]="28" /><p class="lead">{{ error() }}</p><button appButton (click)="run()">Try again</button></div>
      } @else if (result(); as r) {
        @if (r.recommendations.length === 0) {
          <div class="state"><app-icon name="success" [size]="28" /><p class="lead">You have no open tasks to prioritise.</p></div>
        } @else {
          @if (r.dailyFocus) {
            <div class="focus"><app-icon name="sparkles" [size]="16" /><div><strong>Suggested focus</strong><p>{{ r.dailyFocus }}</p></div></div>
          }
          <p class="intro">Recommended order, most important first. Suggested priority changes are optional: accept or reject each one.</p>
          <ol class="list">
            @for (rec of r.recommendations; track rec.taskId) {
              <li class="rec">
                <span class="rank">{{ rec.rank }}</span>
                <div class="body">
                  <div class="head">
                    <a class="name" routerLink="/tasks" [queryParams]="{ task: rec.taskId }" (click)="cancel()">{{ rec.title }}</a>
                    <app-priority-indicator [priority]="rec.currentPriority" />
                    @if (!rec.aiRanked) { <span class="chip" title="The model did not rank this task; it keeps its position from a deterministic score.">Baseline order</span> }
                  </div>
                  <p class="reason">{{ rec.reason }}</p>
                  @if (rec.riskOfDelay) { <p class="risk"><strong>Risk of delay:</strong> {{ rec.riskOfDelay }}</p> }
                  <div class="facts">@for (f of rec.facts; track f) { <span class="chip">{{ f }}</span> }</div>

                  @if (rec.suggestedPriority; as sp) {
                    <div class="suggest" [class.accepted]="decisions()[rec.taskId] === 'accepted'" [class.rejected]="decisions()[rec.taskId] === 'rejected'">
                      <span>Change priority <strong>{{ rec.currentPriority }}</strong> → <strong>{{ sp }}</strong>?</span>
                      <span class="btns">
                        <button appButton size="sm" [variant]="decisions()[rec.taskId] === 'accepted' ? 'primary' : 'secondary'" (click)="decide(rec, 'accepted')">
                          <app-icon name="check" [size]="13" /> Accept</button>
                        <button appButton size="sm" [variant]="decisions()[rec.taskId] === 'rejected' ? 'danger' : 'ghost'" (click)="decide(rec, 'rejected')">Reject</button>
                      </span>
                    </div>
                  }
                </div>
              </li>
            }
          </ol>
        }
      }

      <ng-container modal-footer>
        @if (result(); as r) { <span class="me-auto small text-muted-2">Model: {{ r.model }}</span> }
        <button appButton (click)="cancel()">{{ acceptedCount() ? 'Cancel' : 'Close' }}</button>
        @if (acceptedCount() > 0) {
          <button appButton variant="primary" [loading]="applying()" (click)="apply()">Apply {{ acceptedCount() }} accepted change{{ acceptedCount() === 1 ? '' : 's' }}</button>
        }
      </ng-container>
    </app-modal>
  `,
  styleUrl: './prioritize-modal.scss',
})
export class PrioritizeModalComponent implements OnInit {
  /** Pass an existing result (e.g. from the dashboard) to skip the model call. */
  readonly initial = input<PrioritizationResult | null>(null);
  readonly closed = output<void>();
  readonly resultReady = output<PrioritizationResult>();

  private readonly api = inject(AiApi);
  private readonly toast = inject(ToastService);
  private readonly events = inject(AppEvents);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly loading = signal(false);
  protected readonly error = signal('');
  protected readonly result = signal<PrioritizationResult | null>(null);
  protected readonly decisions = signal<Record<number, Decision>>({});
  protected readonly applying = signal(false);
  protected readonly acceptedCount = computed(() => Object.values(this.decisions()).filter(d => d === 'accepted').length);

  private sub?: Subscription;

  ngOnInit() {
    const initial = this.initial();
    if (initial) this.result.set(initial); else this.run();
    this.destroyRef.onDestroy(() => this.sub?.unsubscribe());
  }

  protected run() {
    this.loading.set(true);
    this.error.set('');
    this.sub?.unsubscribe();
    this.sub = this.api.prioritize().subscribe({
      next: r => { this.result.set(r); this.resultReady.emit(r); this.loading.set(false); },
      error: err => { this.error.set(err?.error?.detail ?? err?.error?.title ?? 'Could not rank your tasks.'); this.loading.set(false); },
    });
  }

  protected decide(rec: PriorityRecommendation, d: Decision) {
    this.decisions.update(m => ({ ...m, [rec.taskId]: m[rec.taskId] === d ? undefined : d }));
  }

  protected cancel() { this.sub?.unsubscribe(); this.closed.emit(); }

  protected apply() {
    const recs = this.result()?.recommendations ?? [];
    const changes = recs
      .filter(r => this.decisions()[r.taskId] === 'accepted' && r.suggestedPriority)
      .map(r => ({ taskId: r.taskId, priority: r.suggestedPriority! }));
    if (changes.length === 0) return;

    this.applying.set(true);
    this.api.applyPriorities(changes).subscribe({
      next: () => {
        this.applying.set(false);
        this.toast.success(`Updated priority on ${changes.length} task${changes.length === 1 ? '' : 's'}`);
        this.events.changed();
        this.closed.emit();
      },
      error: () => this.applying.set(false),
    });
  }
}
