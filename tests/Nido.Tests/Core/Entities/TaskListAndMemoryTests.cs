using Nido.Core.Entities;
using Nido.Tests.Support;

namespace Nido.Tests.Core.Entities;

public class TaskListAndMemoryTests
{
    private static readonly DateTimeOffset Now = TestClock.DefaultNow;

    [Fact]
    public void TaskList_NormalizesColorToUppercase()
    {
        var list = TaskList.Create(Guid.NewGuid(), "Compras", Now, "🛒", "#f2a65a");

        Assert.Equal("#F2A65A", list.ColorHex);
        Assert.Equal("🛒", list.Icon);
    }

    [Theory]
    [InlineData("F2A65A")]
    [InlineData("#F2A65")]
    [InlineData("#GGGGGG")]
    public void TaskList_RejectsInvalidColor(string color) =>
        Assert.Throws<DomainException>(() => TaskList.Create(Guid.NewGuid(), "Compras", Now, "🛒", color));

    [Fact]
    public void TaskList_RejectsEmptyName() =>
        Assert.Throws<DomainException>(() => TaskList.Create(Guid.NewGuid(), " ", Now));

    [Fact]
    public void MemoryNote_NormalizesContentForSearch()
    {
        var note = MemoryNote.Create(Guid.NewGuid(), "Las llaves están en el CAJÓN azul", Now);

        Assert.Equal("las llaves estan en el cajon azul", note.NormalizedContent);
    }

    [Fact]
    public void MemoryNote_Edit_TouchesUpdatedAt()
    {
        var note = MemoryNote.Create(Guid.NewGuid(), "Uno", Now);

        note.Edit("Dos", Now.AddHours(1));

        Assert.Equal("Dos", note.Content);
        Assert.Equal(Now.AddHours(1), note.UpdatedAt);
        Assert.Equal(Now, note.CreatedAt);
    }
}
