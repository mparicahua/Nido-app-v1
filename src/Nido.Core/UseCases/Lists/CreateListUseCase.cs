using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Lists;

public sealed record CreateListCommand(string Name, string Icon = "📝", string ColorHex = "#F2A65A");

public sealed class CreateListUseCase(ITaskListRepository lists, TimeProvider timeProvider)
{
    public async Task<TaskList> ExecuteAsync(CreateListCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var existing = await lists.GetAllAsync(cancellationToken);
        var normalizedName = TextNormalizer.Normalize(command.Name);
        if (existing.Any(l => TextNormalizer.Normalize(l.Name) == normalizedName))
        {
            throw new DomainException($"Ya existe una lista llamada \"{command.Name.Trim()}\".");
        }

        var sortOrder = existing.Count == 0 ? 0 : existing.Max(l => l.SortOrder) + 1;
        var list = TaskList.Create(IdGenerator.NewId(timeProvider), command.Name, timeProvider.GetUtcNow(), command.Icon, command.ColorHex, sortOrder);

        await lists.AddAsync(list, cancellationToken);
        return list;
    }
}
