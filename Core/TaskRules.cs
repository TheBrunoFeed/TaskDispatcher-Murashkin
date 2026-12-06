namespace Dispatcher;

public static class TaskRules
{
    public static bool IsOverdue(TaskItem task, DateTimeOffset at)
    {
        return IsOpen(task) && IsAfterDeadline(task, at);
    }

    public static bool IsCompletedLate(TaskItem task)
    {
        return !IsOpen(task) && task.CompletedAt is { } completed && IsAfterDeadline(task, completed);
    }

    public static TaskItem Start(TaskItem task, DateTimeOffset at)
    {
        RequireTransition(task.Status == TaskStatus.Assigned && at >= task.CreatedAt,
            "Начать можно только назначенную задачу.");
        return task with { Status = TaskStatus.InProgress, StartedAt = at };
    }

    public static TaskItem Complete(TaskItem task, DateTimeOffset at)
    {
        RequireTransition(task.Status == TaskStatus.InProgress && task.StartedAt is { } started && at >= started,
            "Завершить можно только задачу в работе.");
        return task with { Status = TaskStatus.Completed, CompletedAt = at };
    }

    public static DepartmentSummary Summarize(int departmentId, IEnumerable<TaskItem> tasks, DateTimeOffset at)
    {
        int assigned = 0, inProgress = 0, completed = 0, overdue = 0, late = 0;
        foreach (var task in tasks.Where(task => task.DepartmentId == departmentId))
        {
            switch (task.Status)
            {
                case TaskStatus.Assigned: assigned++; break;
                case TaskStatus.InProgress: inProgress++; break;
                case TaskStatus.Completed: completed++; break;
            }
            if (IsOverdue(task, at)) overdue++;
            if (IsCompletedLate(task)) late++;
        }
        return new DepartmentSummary(assigned + inProgress + completed, assigned, inProgress, completed, overdue, late, at);
    }

    private static bool IsOpen(TaskItem task) => task.Status != TaskStatus.Completed;
    private static bool IsAfterDeadline(TaskItem task, DateTimeOffset at) => at > task.DueAt;

    private static void RequireTransition(bool allowed, string message)
    {
        if (!allowed) throw new InvalidOperationException(message);
    }
}
