using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Tasks;

public sealed record CreateTaskCommand(
    string Title,
    Guid? ListId = null,
    DateTimeOffset? DueAt = null,
    string? Notes = null,
    EntitySource Source = EntitySource.Manual);

public sealed class CreateTaskUseCase(ITaskRepository tasks, ITaskListRepository lists, TimeProvider timeProvider)
{
    public async Task<TaskItem> ExecuteAsync(CreateTaskCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.ListId is { } listId && await lists.GetByIdAsync(listId, cancellationToken) is null)
        {
            throw NotFoundException.For<TaskList>(listId);
        }

        var task = TaskItem.Create(
            IdGenerator.NewId(timeProvider),
            command.Title,
            timeProvider.GetUtcNow(),
            command.ListId,
            command.DueAt,
            command.Notes,
            command.Source);

        await tasks.AddAsync(task, cancellationToken);
        return task;
    }
}
