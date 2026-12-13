using Nido.Core.Common;

namespace Nido.Core.Entities;

/// <summary>
/// Algo que el usuario quiere recordar y que no es una tarea:
/// "dejé las llaves de repuesto en el cajón azul", "la talla de zapatos de mamá es 37".
/// </summary>
public sealed class MemoryNote : Entity
{
    public const int MaxContentLength = 2000;

    private MemoryNote(Guid id, DateTimeOffset createdAt, string content, EntitySource source)
        : base(id, createdAt)
    {
        Content = content;
        NormalizedContent = TextNormalizer.Normalize(content);
        Source = source;
    }

    public string Content { get; private set; }

    public string NormalizedContent { get; private set; }

    public EntitySource Source { get; }

    public static MemoryNote Create(Guid id, string content, DateTimeOffset now, EntitySource source = EntitySource.Manual) =>
        new(id, now, ValidateContent(content), source);

    public void Edit(string content, DateTimeOffset now)
    {
        Content = ValidateContent(content);
        NormalizedContent = TextNormalizer.Normalize(Content);
        Touch(now);
    }

    public static MemoryNote Rehydrate(
        Guid id,
        string content,
        EntitySource source,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        DateTimeOffset? deletedAt)
    {
        var note = new MemoryNote(id, createdAt, content, source);
        note.RestoreAudit(createdAt, updatedAt, deletedAt);
        return note;
    }

    private static string ValidateContent(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new DomainException("El recuerdo no puede estar vacío.");
        }

        var trimmed = content.Trim();
        return trimmed.Length <= MaxContentLength
            ? trimmed
            : throw new DomainException($"El recuerdo no puede superar {MaxContentLength} caracteres.");
    }
}
