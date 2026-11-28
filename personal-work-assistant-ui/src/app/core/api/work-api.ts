import { HttpClient, HttpContext, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { SILENT_ERRORS } from '../http/error.interceptor';
import {
  BlockerDto, DashboardDto, NameCount, NoteDto, NoteQuery, SaveBlockerRequest, SaveNoteRequest, SaveTaskRequest,
  SearchResult, TaskDto, TaskHistoryDto, TaskQuery,
} from '../models/api.models';
import { BlockerStatus, TaskPriority, TaskStatus } from '../models/work.models';

function toParams(obj: object): HttpParams {
  let p = new HttpParams();
  for (const [k, v] of Object.entries(obj)) {
    if (v !== undefined && v !== null && v !== '') p = p.set(k, String(v));
  }
  return p;
}

@Injectable({ providedIn: 'root' })
export class TasksApi {
  private http = inject(HttpClient);
  list(q: TaskQuery = {}): Observable<TaskDto[]> { return this.http.get<TaskDto[]>('/api/tasks', { params: toParams(q) }); }
  get(id: number) { return this.http.get<TaskDto>(`/api/tasks/${id}`); }
  create(r: SaveTaskRequest) { return this.http.post<TaskDto>('/api/tasks', r); }
  update(id: number, r: SaveTaskRequest) { return this.http.put<TaskDto>(`/api/tasks/${id}`, r); }
  delete(id: number) { return this.http.delete<void>(`/api/tasks/${id}`); }
  setStatus(id: number, status: TaskStatus) { return this.http.patch<TaskDto>(`/api/tasks/${id}/status`, { status }); }
  setPriority(id: number, priority: TaskPriority) { return this.http.patch<TaskDto>(`/api/tasks/${id}/priority`, { priority }); }
  history(id: number) { return this.http.get<TaskHistoryDto[]>(`/api/tasks/${id}/history`); }
}

@Injectable({ providedIn: 'root' })
export class NotesApi {
  private http = inject(HttpClient);
  list(q: NoteQuery = {}) { return this.http.get<NoteDto[]>('/api/notes', { params: toParams(q) }); }
  create(r: SaveNoteRequest) { return this.http.post<NoteDto>('/api/notes', r); }
  update(id: number, r: SaveNoteRequest) { return this.http.put<NoteDto>(`/api/notes/${id}`, r); }
  delete(id: number) { return this.http.delete<void>(`/api/notes/${id}`); }
}

@Injectable({ providedIn: 'root' })
export class BlockersApi {
  private http = inject(HttpClient);
  list(q: { status?: BlockerStatus | ''; openOnly?: boolean; taskId?: number; q?: string } = {}) {
    return this.http.get<BlockerDto[]>('/api/blockers', { params: toParams(q) });
  }
  create(r: SaveBlockerRequest) { return this.http.post<BlockerDto>('/api/blockers', r); }
  update(id: number, r: SaveBlockerRequest) { return this.http.put<BlockerDto>(`/api/blockers/${id}`, r); }
  resolve(id: number, resolutionNotes: string | null) { return this.http.patch<BlockerDto>(`/api/blockers/${id}/resolve`, { resolutionNotes }); }
  delete(id: number) { return this.http.delete<void>(`/api/blockers/${id}`); }
}

@Injectable({ providedIn: 'root' })
export class DashboardApi {
  private http = inject(HttpClient);
  get(): Observable<DashboardDto> { return this.http.get<DashboardDto>('/api/dashboard'); }
}

@Injectable({ providedIn: 'root' })
export class LookupApi {
  private http = inject(HttpClient);
  categories() { return this.http.get<NameCount[]>('/api/categories'); }
  tags() { return this.http.get<NameCount[]>('/api/tags'); }
  /** Typeahead: failures are shown inline by the search box, not as toasts. */
  search(q: string) {
    return this.http.get<SearchResult>('/api/search', { params: { q }, context: new HttpContext().set(SILENT_ERRORS, true) });
  }
}
