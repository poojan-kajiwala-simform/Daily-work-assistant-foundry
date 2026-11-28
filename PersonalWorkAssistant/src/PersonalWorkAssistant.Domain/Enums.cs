namespace PersonalWorkAssistant.Domain;

public enum WorkTaskStatus { NotStarted = 0, InProgress = 1, Blocked = 2, Completed = 3 }

/// <summary>Numeric order is meaningful: higher = more urgent (used for sorting).</summary>
public enum TaskPriority { Low = 0, Medium = 1, High = 2, Critical = 3 }

public enum BlockerStatus { Open = 0, InProgress = 1, Resolved = 2 }
