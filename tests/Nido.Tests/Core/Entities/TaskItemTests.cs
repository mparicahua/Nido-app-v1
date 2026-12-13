using Nido.Core.Entities;
using Nido.Tests.Support;

namespace Nido.Tests.Core.Entities;

public class TaskItemTests
{
    private static readonly DateTimeOffset Now = TestClock.DefaultNow;

    [Fact]
    public void Create_TrimsTitleAndStartsPending()
    {
        var task = TaskItem.Create(Guid.NewGuid(), "  Comprar Aceite  ", Now);

        Assert.Equal("Comprar Aceite", task.Title);
        Assert.Equal("comprar aceite", task.NormalizedTitle);
        Assert.Equal(TaskItemStatus.Pending, task.Status);
        Assert.Equal(Now, task.CreatedAt);
        Assert.Equal(Now, task.UpdatedAt);
        Assert.Null(task.DeletedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_RejectsEmptyTitle(string title) =>
        Assert.Throws<DomainException>(() => TaskItem.Create(Guid.NewGuid(), title, Now));

    [Fact]
    public void Create_RejectsTooLongTitle() =>
        Assert.Throws<DomainException>(() => TaskItem.Create(Guid.NewGuid(), new string('a', TaskItem.MaxTitleLength + 1), Now));

    [Fact]
    public void Create_RejectsEmptyId() =>
        Assert.Throws<DomainException>(() => TaskItem.Create(Guid.Empty, "Algo", Now));

    [Fact]
    public void Complete_SetsStatusTimestampAndReturnsEvent()
    {
        var listId = Guid.NewGuid();
        var task = TaskItem.Create(Guid.NewGuid(), "Aceite", Now, listId);
        var later = Now.AddHours(2);

        var evt = task.Complete(Guid.NewGuid(), later, EntitySource.Voice);

        Assert.True(task.IsDone);
        Assert.Equal(later, task.CompletedAt);
        Assert.Equal(later, task.UpdatedAt);
        Assert.Equal(CompletionEventKind.Completed, evt.Kind);
        Assert.Equal(task.Id, evt.TaskId);
        Assert.Equal(listId, evt.ListId);
        Assert.Equal("Aceite", evt.TitleSnapshot);
        Assert.Equal(later, evt.OccurredAt);
        Assert.Equal(EntitySource.Voice, evt.Source);
    }

    [Fact]
    public void Complete_TwiceThrows()
    {
        var task = TaskItem.Create(Guid.NewGuid(), "Aceite", Now);
        task.Complete(Guid.NewGuid(), Now);

        Assert.Throws<DomainException>(() => task.Complete(Guid.NewGuid(), Now));
    }

    [Fact]
    public void Reopen_ClearsCompletionAndReturnsEvent()
    {
        var task = TaskItem.Create(Guid.NewGuid(), "Aceite", Now);
        task.Complete(Guid.NewGuid(), Now.AddDays(1));

        var evt = task.Reopen(Guid.NewGuid(), Now.AddDays(5));

        Assert.False(task.IsDone);
        Assert.Null(task.CompletedAt);
        Assert.Equal(CompletionEventKind.Reopened, evt.Kind);
    }

    [Fact]
    public void Reopen_PendingTaskThrows()
    {
        var task = TaskItem.Create(Guid.NewGuid(), "Aceite", Now);
        Assert.Throws<DomainException>(() => task.Reopen(Guid.NewGuid(), Now));
    }

    [Fact]
    public void SoftDelete_MarksDeletedAndBlocksFurtherChanges()
    {
        var task = TaskItem.Create(Guid.NewGuid(), "Aceite", Now);
        var later = Now.AddMinutes(1);

        task.SoftDelete(later);
        task.SoftDelete(later.AddMinutes(1)); // idempotente

        Assert.True(task.IsDeleted);
        Assert.Equal(later, task.DeletedAt);
        Assert.Equal(later, task.UpdatedAt);
        Assert.Throws<DomainException>(() => task.Complete(Guid.NewGuid(), later));
        Assert.Throws<DomainException>(() => task.Rename("Otro", later));
    }

    [Fact]
    public void Rename_UpdatesNormalizedTitle()
    {
        var task = TaskItem.Create(Guid.NewGuid(), "Aceite", Now);

        task.Rename("Ácido Fólico", Now.AddMinutes(1));

        Assert.Equal("Ácido Fólico", task.Title);
        Assert.Equal("acido folico", task.NormalizedTitle);
    }

    [Fact]
    public void UpdatedAt_NeverMovesBackwards()
    {
        var task = TaskItem.Create(Guid.NewGuid(), "Aceite", Now);

        task.Reschedule(Now.AddDays(1), Now.AddMinutes(-10));

        Assert.Equal(Now, task.UpdatedAt);
    }

    [Fact]
    public void CompletionEvent_KeepsTitleSnapshotAfterRename()
    {
        var task = TaskItem.Create(Guid.NewGuid(), "Aceite", Now);
        var evt = task.Complete(Guid.NewGuid(), Now);

        task.Rename("Aceite de girasol", Now.AddMinutes(1));

        Assert.Equal("Aceite", evt.TitleSnapshot);
    }
}
