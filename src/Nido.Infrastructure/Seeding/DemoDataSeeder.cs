using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.Infrastructure.Seeding;

/// <summary>
/// Carga datos de demostración la primera vez que se abre la app (fase 0: pantallas maquetadas).
/// Las fechas se calculan respecto al momento actual para que "Hoy" siempre tenga contenido.
/// </summary>
public sealed class DemoDataSeeder(
    ITaskListRepository lists,
    ITaskRepository tasks,
    IMemoryNoteRepository memories,
    TimeProvider timeProvider)
{
    /// <returns><c>true</c> si se insertaron datos; <c>false</c> si la base ya tenía contenido.</returns>
    public async Task<bool> SeedIfEmptyAsync(CancellationToken cancellationToken = default)
    {
        if ((await lists.GetAllAsync(cancellationToken)).Count > 0)
        {
            return false;
        }

        var now = timeProvider.GetUtcNow();
        var today = LocalToday();

        var compras = await AddListAsync("Compras", "🛒", "#F2A65A", 0, now.AddDays(-60), cancellationToken);
        var casa = await AddListAsync("Casa", "🏠", "#6CC3B5", 1, now.AddDays(-60), cancellationToken);
        var trabajo = await AddListAsync("Trabajo", "💼", "#8E9BFF", 2, now.AddDays(-60), cancellationToken);
        var salud = await AddListAsync("Salud", "🌿", "#E58FA8", 3, now.AddDays(-60), cancellationToken);

        // Compras: el aceite tiene historia (se compró, se acabó y se volvió a comprar).
        var aceite = await AddTaskAsync("Aceite de oliva", compras.Id, null, now.AddDays(-40), EntitySource.Voice, cancellationToken);
        await CompleteAsync(aceite, now.AddDays(-34), cancellationToken);
        await ReopenAsync(aceite, now.AddDays(-6), cancellationToken);
        await CompleteAsync(aceite, now.AddDays(-3), cancellationToken);

        var detergente = await AddTaskAsync("Detergente", compras.Id, null, now.AddDays(-5), EntitySource.Manual, cancellationToken);
        await CompleteAsync(detergente, now.AddDays(-1), cancellationToken);

        await AddTaskAsync("Pan integral", compras.Id, null, now.AddDays(-1), EntitySource.Voice, cancellationToken);
        await AddTaskAsync("Huevos", compras.Id, null, now.AddDays(-1), EntitySource.Voice, cancellationToken);
        await AddTaskAsync("Café en grano", compras.Id, null, now.AddHours(-5), EntitySource.Manual, cancellationToken);

        // Casa
        await AddTaskAsync("Cambiar el filtro del agua", casa.Id, today.AddDays(-1).AddHours(19), now.AddDays(-7), EntitySource.Manual, cancellationToken);
        await AddTaskAsync("Regar las plantas", casa.Id, today.AddHours(18), now.AddDays(-2), EntitySource.Voice, cancellationToken);
        await AddTaskAsync("Sacar la basura", casa.Id, today.AddHours(21), now.AddDays(-1), EntitySource.Voice, cancellationToken);
        var luz = await AddTaskAsync("Pagar la luz", casa.Id, today.AddHours(12), now.AddDays(-4), EntitySource.Manual, cancellationToken);
        await CompleteAsync(luz, Earlier(today.AddHours(8.5), now), cancellationToken);

        // Trabajo
        await AddTaskAsync("Revisar el pull request de Nido", trabajo.Id, today.AddHours(11), now.AddDays(-1), EntitySource.Manual, cancellationToken);
        await AddTaskAsync("Preparar la demo del viernes", trabajo.Id, today.AddDays(2).AddHours(10), now.AddDays(-3), EntitySource.Manual, cancellationToken);

        // Salud
        var vitamina = await AddTaskAsync("Tomar vitamina D", salud.Id, today.AddHours(9), now.AddDays(-10), EntitySource.Manual, cancellationToken);
        await CompleteAsync(vitamina, Earlier(today.AddHours(9.25), now), cancellationToken);
        await AddTaskAsync("Agendar cita con el dentista", salud.Id, null, now.AddDays(-8), EntitySource.Voice, cancellationToken);

        // Sin lista
        await AddTaskAsync("Llamar a mamá", null, today.AddHours(20), now.AddHours(-3), EntitySource.Voice, cancellationToken);
        await AddTaskAsync("Leer 20 páginas", null, null, now.AddDays(-2), EntitySource.Manual, cancellationToken);

        // Recuerdos
        await AddMemoryAsync("Las llaves de repuesto están en el cajón azul del recibidor.", now.AddDays(-20), cancellationToken);
        await AddMemoryAsync("La talla de zapatos de mamá es 37.", now.AddDays(-12), cancellationToken);
        await AddMemoryAsync("La clave del wifi de invitados está pegada detrás del router.", now.AddDays(-4), cancellationToken);

        return true;
    }

    /// <summary>Medianoche local de hoy, expresada como instante.</summary>
    private DateTimeOffset LocalToday()
    {
        var zone = timeProvider.LocalTimeZone;
        var localDate = TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).Date;
        return new DateTimeOffset(localDate, zone.GetUtcOffset(localDate));
    }

    /// <summary>Evita registrar como hecho algo "en el futuro" si la app se abre muy temprano.</summary>
    private static DateTimeOffset Earlier(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    private async Task<TaskList> AddListAsync(string name, string icon, string color, int order, DateTimeOffset createdAt, CancellationToken ct)
    {
        var list = TaskList.Create(IdGenerator.NewId(timeProvider), name, createdAt, icon, color, order);
        await lists.AddAsync(list, ct);
        return list;
    }

    private async Task<TaskItem> AddTaskAsync(string title, Guid? listId, DateTimeOffset? dueAt, DateTimeOffset createdAt, EntitySource source, CancellationToken ct)
    {
        var task = TaskItem.Create(IdGenerator.NewId(timeProvider), title, createdAt, listId, dueAt, source: source);
        await tasks.AddAsync(task, ct);
        return task;
    }

    private async Task CompleteAsync(TaskItem task, DateTimeOffset at, CancellationToken ct) =>
        await tasks.UpdateWithEventAsync(task, task.Complete(IdGenerator.NewId(timeProvider), at), ct);

    private async Task ReopenAsync(TaskItem task, DateTimeOffset at, CancellationToken ct) =>
        await tasks.UpdateWithEventAsync(task, task.Reopen(IdGenerator.NewId(timeProvider), at), ct);

    private async Task AddMemoryAsync(string content, DateTimeOffset createdAt, CancellationToken ct) =>
        await memories.AddAsync(MemoryNote.Create(IdGenerator.NewId(timeProvider), content, createdAt, EntitySource.Voice), ct);
}
