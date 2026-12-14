using Nido.Core.Abstractions;
using Nido.Core.Common;
using Nido.Core.Entities;

namespace Nido.Core.UseCases.Assistant;

/// <summary>
/// Convierte lo que entendió un intérprete (de una frase, un texto o una foto) en tareas propuestas:
/// resuelve la lista, la fecha y recorta el título.
/// </summary>
public static class TaskProposalBuilder
{
    /// <summary>Hora para tareas con fecha pero sin hora ("mañana").</summary>
    public static readonly TimeOnly DefaultDueTime = new(9, 0);

    /// <summary>Tareas nuevas a partir de las interpretadas (ignora las que no tienen título).</summary>
    public static List<ProposedTask> CreateItems(
        IEnumerable<InterpretedTask> interpreted,
        IReadOnlyList<TaskList> allLists,
        InterpretationContext context) =>
        [
            .. interpreted
                .Where(t => !string.IsNullOrWhiteSpace(t.Title))
                .Select(t =>
                {
                    var list = ResolveList(t.ListName, allLists);
                    return new ProposedTask(
                        ProposedTaskKind.Create,
                        Title(t.Title),
                        ListId: list?.Id,
                        ListName: list?.Name,
                        DueAt: ToDueAt(t, context),
                        Repeat: t.Repeat is TaskRepeat.None ? null : t.Repeat);
                }),
        ];

    /// <summary>La lista con ese nombre (o la que lo contiene: "compra" → "Compras").</summary>
    public static TaskList? ResolveList(string? name, IReadOnlyList<TaskList> allLists)
    {
        var wanted = TextNormalizer.Normalize(name);
        if (wanted.Length == 0)
        {
            return null;
        }

        return allLists.FirstOrDefault(l => TextNormalizer.Normalize(l.Name) == wanted)
               ?? allLists.FirstOrDefault(l =>
               {
                   var listName = TextNormalizer.Normalize(l.Name);
                   return listName.Contains(wanted, StringComparison.Ordinal) || wanted.Contains(listName, StringComparison.Ordinal);
               });
    }

    /// <summary>Fecha límite: el día y la hora dichos; sin hora, a las 9:00; solo hora, hoy.</summary>
    public static DateTimeOffset? ToDueAt(InterpretedTask task, InterpretationContext context)
    {
        if (task.DueDate is null && task.DueTime is null)
        {
            return null;
        }

        var date = task.DueDate ?? context.Today;
        var local = date.ToDateTime(task.DueTime ?? DefaultDueTime, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, context.TimeZone.GetUtcOffset(local));
    }

    /// <summary>Título con mayúscula inicial y dentro del largo máximo.</summary>
    public static string Title(string text)
    {
        var title = RuleBasedInterpreter.Capitalize(text.Trim());
        return title.Length <= TaskItem.MaxTitleLength ? title : title[..TaskItem.MaxTitleLength].TrimEnd();
    }
}
