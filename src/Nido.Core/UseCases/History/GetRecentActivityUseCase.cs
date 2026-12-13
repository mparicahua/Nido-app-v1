using Nido.Core.Abstractions;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.History;

public sealed class GetRecentActivityUseCase(ICompletionHistoryRepository history)
{
    public Task<IReadOnlyList<CompletionEvent>> ExecuteAsync(int limit = 20, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        return history.GetRecentAsync(limit, cancellationToken);
    }
}
