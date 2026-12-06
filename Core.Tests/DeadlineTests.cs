using Dispatcher;
using NUnit.Framework;
using State = Dispatcher.TaskStatus;

namespace Dispatcher.Tests;

public class DeadlineTests
{
    private static readonly DateTimeOffset Created = new(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(3));
    private static readonly DateTimeOffset Deadline = Created.AddHours(2);
    private static TaskItem Task() => new(1, 10, 1, 2, "Сводка", "", Created, Deadline);

    [TestCase(-1, false)]
    [TestCase(0, false)]
    [TestCase(1, true)]
    public void OpenTaskBecomesOverdueAfterDeadline(int minutes, bool expected) =>
        Assert.That(TaskRules.IsOverdue(Task(), Deadline.AddMinutes(minutes)), Is.EqualTo(expected));

    [TestCase(0, false)]
    [TestCase(1, true)]
    public void CompletedTaskIsCountedAsLateOnlyAfterDeadline(int minutes, bool expected)
    {
        var task = Task() with { Status = State.Completed, StartedAt = Created, CompletedAt = Deadline.AddMinutes(minutes) };
        Assert.That(TaskRules.IsCompletedLate(task), Is.EqualTo(expected));
        Assert.That(TaskRules.IsOverdue(task, Deadline.AddDays(1)), Is.False);
    }

    [Test]
    public void StartSetsStatusAndTimeAndRejectsRepeat()
    {
        var now = Created.AddMinutes(5);
        var started = TaskRules.Start(Task(), now);
        Assert.That((started.Status, started.StartedAt), Is.EqualTo((State.InProgress, (DateTimeOffset?)now)));
        Assert.Throws<InvalidOperationException>((Action)(() => TaskRules.Start(started, now)));
        Assert.Throws<InvalidOperationException>((Action)(() => TaskRules.Start(Task(), Created.AddSeconds(-1))));
    }

    [Test]
    public void CompleteRequiresStartAndPreservesLateCompletion()
    {
        Assert.Throws<InvalidOperationException>((Action)(() => TaskRules.Complete(Task(), Deadline)));
        var started = TaskRules.Start(Task(), Created.AddMinutes(2));
        Assert.Throws<InvalidOperationException>((Action)(() => TaskRules.Complete(started, Created)));
        var now = Deadline.AddMinutes(1);
        var finished = TaskRules.Complete(started, now);
        Assert.That((finished.Status, finished.CompletedAt), Is.EqualTo((State.Completed, (DateTimeOffset?)now)));
        Assert.That(TaskRules.IsCompletedLate(finished), Is.True);
    }

    [Test]
    public void SummaryUsesAssignmentDepartmentAndCountsLateSeparately()
    {
        var task = Task();
        var now = Deadline.AddMinutes(15);
        TaskItem[] tasks = [task, task with { Id = 2, DueAt = now, Status = State.InProgress, StartedAt = Created },
            task with { Id = 3, Status = State.Completed, StartedAt = Created, CompletedAt = now },
            task with { Id = 4, DepartmentId = 11 }];
        Assert.That(TaskRules.Summarize(10, tasks, now), Is.EqualTo(new DepartmentSummary(3, 1, 1, 1, 1, 1, now)));
        Assert.That(TaskRules.Summarize(99, tasks, now), Is.EqualTo(new DepartmentSummary(0, 0, 0, 0, 0, 0, now)));
    }
}


