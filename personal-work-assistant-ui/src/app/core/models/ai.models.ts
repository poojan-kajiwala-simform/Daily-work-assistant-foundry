import { DateOnly, SaveBlockerRequest, SaveTaskRequest, TaskDto, BlockerDto, UtcTimestamp } from './api.models';
import { TaskPriority, TaskStatus } from './work.models';

// ---- note -> tasks ----
export interface ExtractedTask {
  title: string;
  description: string | null;
  status: TaskStatus;
  /** Null when the note does not state a priority (the AI is not allowed to guess). */
  priority: TaskPriority | null;
  dueDate: DateOnly | null;
  dependsOn: string | null;
  evidence: string | null;
  kind: 'action' | 'followUp';
  possibleDuplicateOfTaskId: number | null;
  possibleDuplicateTitle: string | null;
}

export interface ExtractedBlocker { title: string; description: string | null; evidence: string | null; }

export interface ExtractionDraft {
  noteId: number;
  tasks: ExtractedTask[];
  blockers: ExtractedBlocker[];
  warnings: string[];
  model: string;
}

export interface ConfirmExtractionRequest { tasks: SaveTaskRequest[]; blockers: SaveBlockerRequest[]; }
export interface ConfirmExtractionResult { tasks: TaskDto[]; blockers: BlockerDto[]; }

// ---- prioritisation ----
export interface PriorityRecommendation {
  rank: number;
  taskId: number;
  title: string;
  reason: string;
  riskOfDelay: string | null;
  currentPriority: TaskPriority;
  suggestedPriority: TaskPriority | null;
  facts: string[];
  aiRanked: boolean;
}

export interface PrioritizationResult {
  recommendations: PriorityRecommendation[];
  dailyFocus: string | null;
  model: string;
  generatedAt: UtcTimestamp;
}

// ---- summaries ----
export interface SummarySource { type: 'task' | 'blocker' | 'note'; id: number; title: string; date: DateOnly | null; }

export interface SummaryDraft {
  markdown: string;
  sources: SummarySource[];
  model: string;
  generatedAt: UtcTimestamp;
  from: DateOnly;
  to: DateOnly;
}

export interface SavedSummary { date: DateOnly; content: string; model: string | null; updatedAt: UtcTimestamp; }

// ---- chat ----
export interface ChatSource { type: 'task' | 'note' | 'blocker' | 'summary' | 'weekly'; id: number; title: string; date: DateOnly | null; }

export interface ChatAnswer {
  answer: string;
  sources: ChatSource[];
  mode: 'database' | 'semantic' | 'keyword';
  aiUsed: boolean;
  notice: string | null;
}
