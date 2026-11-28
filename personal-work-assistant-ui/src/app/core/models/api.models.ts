import { BlockerStatus, TaskPriority, TaskStatus } from './work.models';

/** ISO calendar date (yyyy-MM-dd). */
export type DateOnly = string;
/** ISO UTC timestamp. */
export type UtcTimestamp = string;

export interface TaskDto {
  id: number;
  title: string;
  description: string | null;
  status: TaskStatus;
  priority: TaskPriority;
  startDate: DateOnly | null;
  dueDate: DateOnly | null;
  completedAt: UtcTimestamp | null;
  categoryId: number | null;
  categoryName: string | null;
  tags: string[];
  blockerDescription: string | null;
  comments: string | null;
  dependsOnTaskId: number | null;
  dependsOnTaskTitle: string | null;
  noteIds: number[];
  isOverdue: boolean;
  createdAt: UtcTimestamp;
  updatedAt: UtcTimestamp;
}

export interface SaveTaskRequest {
  title: string;
  description: string | null;
  status: TaskStatus;
  priority: TaskPriority;
  startDate: DateOnly | null;
  dueDate: DateOnly | null;
  categoryName: string | null;
  tags: string[];
  blockerDescription: string | null;
  comments: string | null;
  dependsOnTaskId: number | null;
}

export type TaskView = 'All' | 'Today' | 'Overdue' | 'Upcoming';
export type TaskSort = 'Priority' | 'DueDate' | 'Created';

export interface TaskQuery {
  status?: TaskStatus | '';
  priority?: TaskPriority | '';
  category?: string;
  tag?: string;
  q?: string;
  view?: TaskView;
  sort?: TaskSort;
  desc?: boolean;
}

export interface TaskHistoryDto {
  id: number;
  field: string;
  oldValue: string | null;
  newValue: string | null;
  changedAt: UtcTimestamp;
}

export interface LinkedTaskDto { id: number; title: string; status: TaskStatus; }

export interface NoteDto {
  id: number;
  content: string;
  noteDate: DateOnly;
  tasks: LinkedTaskDto[];
  createdAt: UtcTimestamp;
  updatedAt: UtcTimestamp;
}

export interface SaveNoteRequest {
  content: string;
  noteDate: DateOnly | null;
  taskIds: number[];
}

export interface NoteQuery { date?: DateOnly; q?: string; taskId?: number; }

export interface BlockerDto {
  id: number;
  title: string;
  description: string | null;
  taskId: number | null;
  taskTitle: string | null;
  identifiedOn: DateOnly;
  status: BlockerStatus;
  impact: string | null;
  resolutionNotes: string | null;
  resolvedAt: UtcTimestamp | null;
  createdAt: UtcTimestamp;
  updatedAt: UtcTimestamp;
}

export interface SaveBlockerRequest {
  title: string;
  description: string | null;
  taskId: number | null;
  identifiedOn: DateOnly | null;
  status: BlockerStatus;
  impact: string | null;
  resolutionNotes: string | null;
}

export interface NameCount { name: string; count: number; }

export interface SearchResult {
  tasks: { id: number; title: string; status: TaskStatus }[];
  notes: { id: number; noteDate: DateOnly; excerpt: string }[];
  blockers: { id: number; title: string; status: BlockerStatus }[];
}

export interface DashboardDto {
  stats: { total: number; completed: number; pending: number; overdue: number; highPriority: number; dueToday: number; openBlockers: number };
  weeklyCompletion: { date: DateOnly; completed: number }[];
  statusDistribution: { status: TaskStatus; count: number }[];
  todaysFocus: DashboardTask[];
  upcomingDeadlines: DashboardTask[];
  openBlockers: { id: number; title: string; taskId: number | null; taskTitle: string | null; identifiedOn: DateOnly; status: BlockerStatus }[];
  recentNotes: { id: number; noteDate: DateOnly; excerpt: string }[];
  recentActivity: { taskId: number; taskTitle: string; field: string; oldValue: string | null; newValue: string | null; at: UtcTimestamp }[];
}

export interface DashboardTask {
  id: number; title: string; status: TaskStatus; priority: TaskPriority; dueDate: DateOnly | null; isOverdue: boolean;
}
