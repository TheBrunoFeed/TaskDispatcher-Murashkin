namespace Dispatcher;

public enum TaskStatus { Assigned, InProgress, Completed }

public sealed record TaskItem(int Id, int DepartmentId, int AuthorId, int EmployeeId,
    string Title, string Description, DateTimeOffset CreatedAt, DateTimeOffset DueAt,
    TaskStatus Status = TaskStatus.Assigned, DateTimeOffset? StartedAt = null,
    DateTimeOffset? CompletedAt = null);

public sealed record DepartmentSummary(int Total, int Assigned, int InProgress, int Completed,
    int Overdue, int CompletedLate, DateTimeOffset BuiltAt);
