import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, of, throwError } from 'rxjs';
import { TaskDto } from '../models/api.models';
import {
  ChatAnswer, ConfirmExtractionRequest, ConfirmExtractionResult, ExtractionDraft, PrioritizationResult, SavedSummary, SummaryDraft,
} from '../models/ai.models';
import { AiModel, AiStatusDto, IndexStatus } from '../models/system.models';
import { TaskPriority } from '../models/work.models';
import { SILENT_ERRORS } from '../http/error.interceptor';

export type SummaryKind = 'daily' | 'weekly';

/** All local-AI endpoints. Long-running calls are cancelled by unsubscribing (the server sees the aborted request). */
@Injectable({ providedIn: 'root' })
export class AiApi {
  private http = inject(HttpClient);

  // runtime
  initialize() { return this.http.post<AiStatusDto>('/api/ai/initialize', {}); }
  models() { return this.http.get<AiModel[]>('/api/ai/models'); }
  selectModels(chatModel: string, embeddingModel: string | null) { return this.http.put<AiStatusDto>('/api/ai/config', { chatModel, embeddingModel }); }
  indexStatus() { return this.http.get<IndexStatus>('/api/ai/index'); }
  reindex() { return this.http.post<IndexStatus>('/api/ai/reindex', {}); }

  // note -> tasks
  extract(noteId: number) { return this.http.post<ExtractionDraft>(`/api/notes/${noteId}/extract`, {}); }
  confirmExtraction(noteId: number, body: ConfirmExtractionRequest) {
    return this.http.post<ConfirmExtractionResult>(`/api/notes/${noteId}/extract/confirm`, body);
  }

  // prioritisation
  prioritize() { return this.http.post<PrioritizationResult>('/api/ai/prioritize', {}); }
  applyPriorities(changes: { taskId: number; priority: TaskPriority }[]) {
    return this.http.post<TaskDto[]>('/api/ai/prioritize/apply', { changes });
  }

  // summaries (daily: any date; weekly: any date inside the week)
  getSummary(kind: SummaryKind, date: string): Observable<SavedSummary | null> {
    return this.http.get<SavedSummary>(`/api/summaries/${kind}/${date}`, { context: new HttpContext().set(SILENT_ERRORS, true) }).pipe(
      catchError(err => (err.status === 404 ? of(null) : throwError(() => err))),
    );
  }
  generateSummary(kind: SummaryKind, date: string) { return this.http.post<SummaryDraft>(`/api/summaries/${kind}/${date}/generate`, {}); }
  saveSummary(kind: SummaryKind, date: string, content: string, model: string | null) {
    return this.http.put<SavedSummary>(`/api/summaries/${kind}/${date}`, { content, model });
  }
  exportPdf(title: string, markdown: string): Observable<Blob> {
    return this.http.post('/api/summaries/export/pdf', { title, markdown }, { responseType: 'blob' }).pipe(map(b => b));
  }

  // chat
  ask(question: string) { return this.http.post<ChatAnswer>('/api/chat', { question }); }
}
