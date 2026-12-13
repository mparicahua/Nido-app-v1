using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Memories;

/// <summary>Guarda algo para recordar: "las llaves de repuesto están en el cajón azul".</summary>
public sealed class SaveMemoryUseCase(IMemoryNoteRepository memories, TimeProvider timeProvider)
{
    public async Task<MemoryNote> ExecuteAsync(string content, EntitySource source = EntitySource.Manual, CancellationToken cancellationToken = default)
    {
        var note = MemoryNote.Create(IdGenerator.NewId(timeProvider), content, timeProvider.GetUtcNow(), source);
        await memories.AddAsync(note, cancellationToken);
        return note;
    }
}
