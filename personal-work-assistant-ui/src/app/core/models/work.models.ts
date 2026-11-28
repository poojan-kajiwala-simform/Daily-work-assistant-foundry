// Enum values mirror the backend (serialized by name).
export type TaskStatus = 'NotStarted' | 'InProgress' | 'Blocked' | 'Completed';
export type TaskPriority = 'Low' | 'Medium' | 'High' | 'Critical';
export type BlockerStatus = 'Open' | 'InProgress' | 'Resolved';

export const TASK_STATUSES: readonly { value: TaskStatus; label: string }[] = [
  { value: 'NotStarted', label: 'Not Started' },
  { value: 'InProgress', label: 'In Progress' },
  { value: 'Blocked', label: 'Blocked' },
  { value: 'Completed', label: 'Completed' },
];

export const TASK_PRIORITIES: readonly { value: TaskPriority; label: string }[] = [
  { value: 'Low', label: 'Low' },
  { value: 'Medium', label: 'Medium' },
  { value: 'High', label: 'High' },
  { value: 'Critical', label: 'Critical' },
];

export const BLOCKER_STATUSES: readonly { value: BlockerStatus; label: string }[] = [
  { value: 'Open', label: 'Open' },
  { value: 'InProgress', label: 'In Progress' },
  { value: 'Resolved', label: 'Resolved' },
];
