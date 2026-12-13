using Nido.Core.Abstractions;
using Nido.Core.Entities;

namespace Nido.Tests.Support;

/// <summary>Dobles en memoria para probar casos de uso sin SQLite.</summary>
internal sealed class InMemoryStore : ITaskRepository, ITaskListRepository, ICompletionHistoryRepository, IMemoryNoteRepository
{
    public List<TaskItem> Tasks { get; } = [];

    public List<TaskList> Lists { get; } = [];

    public List<CompletionEvent> Events { get; } = [];

    public List<MemoryNote> Notes { get; } = [];

    // ITaskRepository
    public Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Tasks.FirstOrDefault(t => t.Id == id && !t.IsDeleted));

    public Task<IReadOnlyList<TaskItem>> GetByListAsync(Guid listId, CancellationToken cancellationToken = default) =>
        Result(Tasks.Where(t => t.ListId == listId && !t.IsDeleted));

    public Task<IReadOnlyList<TaskItem>> GetPendingDueBeforeAsync(DateTimeOffset before, CancellationToken cancellationToken = default) =>
        Result(Tasks.Where(t => !t.IsDeleted && !t.IsDone && t.DueAt < before));

    public Task<IReadOnlyList<TaskItem>> GetPendingWithoutDueDateAsync(CancellationToken cancellationToken = default) =>
        Result(Tasks.Where(t => !t.IsDeleted && !t.IsDone && t.DueAt is null && t.ListId is null));

    public Task<IReadOnlyList<TaskItem>> GetCompletedBetweenAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default) =>
        Result(Tasks.Where(t => !t.IsDeleted && t.IsDone && t.CompletedAt >= from && t.CompletedAt < to));

    public Task<IReadOnlyList<TaskItem>> FindPendingByTitleAsync(string normalizedTerm, int limit, CancellationToken cancellationToken = default) =>
        Result(Tasks
            .Where(t => !t.IsDeleted && !t.IsDone && t.NormalizedTitle.Contains(normalizedTerm, StringComparison.Ordinal))
            .OrderByDescending(t => t.CreatedAt)
            .Take(limit));

    public Task<IReadOnlyDictionary<Guid, (int Pending, int Total)>> CountByListAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyDictionary<Guid, (int, int)> counts = Tasks
            .Where(t => !t.IsDeleted && t.ListId is not null)
            .GroupBy(t => t.ListId!.Value)
            .ToDictionary(g => g.Key, g => (g.Count(t => !t.IsDone), g.Count()));
        return Task.FromResult(counts);
    }

    public Task AddAsync(TaskItem task, CancellationToken cancellationToken = default)
    {
        Tasks.Add(task);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(TaskItem task, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task UpdateWithEventAsync(TaskItem task, CompletionEvent completionEvent, CancellationToken cancellationToken = default)
    {
        Events.Add(completionEvent);
        return Task.CompletedTask;
    }

    public Task AddWithEventAsync(TaskItem task, CompletionEvent completionEvent, CancellationToken cancellationToken = default)
    {
        Tasks.Add(task);
        Events.Add(completionEvent);
        return Task.CompletedTask;
    }

    // ITaskListRepository
    Task<TaskList?> ITaskListRepository.GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Lists.FirstOrDefault(l => l.Id == id && !l.IsDeleted));

    public Task<IReadOnlyList<TaskList>> GetAllAsync(CancellationToken cancellationToken = default) =>
        Result(Lists.Where(l => !l.IsDeleted).OrderBy(l => l.SortOrder));

    public Task AddAsync(TaskList list, CancellationToken cancellationToken = default)
    {
        Lists.Add(list);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(TaskList list, CancellationToken cancellationToken = default) => Task.CompletedTask;

    // ICompletionHistoryRepository
    public Task<IReadOnlyList<CompletionEvent>> FindByTitleAsync(string normalizedTerm, int limit, CancellationToken cancellationToken = default) =>
        Result(Events.Where(e => e.NormalizedTitle.Contains(normalizedTerm, StringComparison.Ordinal)).OrderByDescending(e => e.OccurredAt).Take(limit));

    public Task<IReadOnlyList<CompletionEvent>> GetForTaskAsync(Guid taskId, CancellationToken cancellationToken = default) =>
        Result(Events.Where(e => e.TaskId == taskId).OrderByDescending(e => e.OccurredAt));

    public Task<IReadOnlyList<CompletionEvent>> GetRecentAsync(int limit, CancellationToken cancellationToken = default) =>
        Result(Events.OrderByDescending(e => e.OccurredAt).Take(limit));

    // IMemoryNoteRepository
    public Task AddAsync(MemoryNote note, CancellationToken cancellationToken = default)
    {
        Notes.Add(note);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(MemoryNote note, CancellationToken cancellationToken = default) => Task.CompletedTask;

    Task<IReadOnlyList<MemoryNote>> IMemoryNoteRepository.GetRecentAsync(int limit, CancellationToken cancellationToken) =>
        Result(Notes.Where(n => !n.IsDeleted).OrderByDescending(n => n.CreatedAt).Take(limit));

    public Task<IReadOnlyList<MemoryNote>> SearchAsync(string normalizedTerm, int limit, CancellationToken cancellationToken = default) =>
        Result(Notes.Where(n => !n.IsDeleted && n.NormalizedContent.Contains(normalizedTerm, StringComparison.Ordinal)).Take(limit));

    private static Task<IReadOnlyList<T>> Result<T>(IEnumerable<T> items) => Task.FromResult<IReadOnlyList<T>>(items.ToList());
}
