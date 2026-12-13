namespace Nido.Core.Entities;

/// <summary>Agrupa tareas: "Compras", "Casa", "Trabajo"…</summary>
public sealed class TaskList : Entity
{
    public const int MaxNameLength = 60;

    private TaskList(Guid id, DateTimeOffset createdAt, string name, string icon, string colorHex, int sortOrder)
        : base(id, createdAt)
    {
        Name = name;
        Icon = icon;
        ColorHex = colorHex;
        SortOrder = sortOrder;
    }

    public string Name { get; private set; }

    /// <summary>Emoji que representa la lista en la interfaz.</summary>
    public string Icon { get; private set; }

    /// <summary>Color de acento en formato #RRGGBB.</summary>
    public string ColorHex { get; private set; }

    public int SortOrder { get; private set; }

    public static TaskList Create(Guid id, string name, DateTimeOffset now, string icon = "📝", string colorHex = "#F2A65A", int sortOrder = 0) =>
        new(id, now, ValidateName(name), string.IsNullOrWhiteSpace(icon) ? "📝" : icon.Trim(), ValidateColor(colorHex), sortOrder);

    public void Rename(string name, DateTimeOffset now)
    {
        Name = ValidateName(name);
        Touch(now);
    }

    public void Restyle(string icon, string colorHex, DateTimeOffset now)
    {
        Icon = string.IsNullOrWhiteSpace(icon) ? Icon : icon.Trim();
        ColorHex = ValidateColor(colorHex);
        Touch(now);
    }

    public static TaskList Rehydrate(
        Guid id,
        string name,
        string icon,
        string colorHex,
        int sortOrder,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        DateTimeOffset? deletedAt)
    {
        var list = new TaskList(id, createdAt, name, icon, colorHex, sortOrder);
        list.RestoreAudit(createdAt, updatedAt, deletedAt);
        return list;
    }

    private static string ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("La lista necesita un nombre.");
        }

        var trimmed = name.Trim();
        return trimmed.Length <= MaxNameLength
            ? trimmed
            : throw new DomainException($"El nombre no puede superar {MaxNameLength} caracteres.");
    }

    private static string ValidateColor(string colorHex)
    {
        var isValid = colorHex is { Length: 7 } && colorHex[0] == '#' && colorHex.Skip(1).All(Uri.IsHexDigit);
        return isValid ? colorHex.ToUpperInvariant() : throw new DomainException($"Color inválido: \"{colorHex}\".");
    }
}
