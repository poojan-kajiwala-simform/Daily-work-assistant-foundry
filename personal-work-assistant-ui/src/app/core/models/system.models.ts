export interface HealthDto {
  status: string;
  databaseAvailable: boolean;
  version: string;
  timestampUtc: string;
}

export type AiState = 'Unavailable' | 'Initializing' | 'ModelLoading' | 'Available' | 'Error';

export interface AiStatusDto {
  state: AiState;
  message: string;
  chatModel: string | null;
  embeddingModel: string | null;
  /** Download progress while a model is being fetched. */
  progressPercent: number | null;
  embeddingsAvailable: boolean;
}

export interface AiModel {
  alias: string;
  id: string;
  task: string;
  sizeMb: number | null;
  contextLength: number | null;
  cached: boolean;
}

export interface IndexStatus { indexed: number; pending: number; model: string | null; }
