namespace Nido.App.ViewModels;

/// <summary>Colores de una categoría en el tema actual.</summary>
/// <param name="Pastel">Fondo de la tarjeta de la lista.</param>
/// <param name="Ink">Color fuerte: puntos, círculos de check y nuevas listas.</param>
/// <param name="Deep">Texto sobre el fondo pastel.</param>
public sealed record CategoryColors(Color Pastel, Color Ink, Color Deep);

/// <summary>
/// Las cinco familias de color del diseño (naranja, morado, verde, amarillo y azul) en claro y oscuro.
/// Cada lista guarda un color #RRGGBB; aquí se traduce a su familia para pintarla.
/// </summary>
internal static class CategoryPalette
{
    private sealed record Family(string Key, string LightPastel, string LightInk, string LightDeep, string DarkPastel, string DarkInk);

    private static readonly Family[] Families =
    [
        new("orange", "#F9D9CB", "#C4461C", "#7A3417", "#3B2219", "#FFB38F"),
        new("purple", "#DEDAFB", "#4F3FD0", "#3B2FA3", "#29244F", "#C4BBFF"),
        new("green", "#D6E6CF", "#3F7A36", "#2F5E28", "#1F2F1C", "#A8DD9B"),
        new("yellow", "#F6E6B0", "#8A6A0A", "#6E5408", "#352B0F", "#EBCF75"),
        new("blue", "#D3E6F4", "#2A6C9C", "#1F5378", "#172B3B", "#9CCBF0"),
    ];

    /// <summary>Colores que guardaban las listas de ejemplo antes del rediseño.</summary>
    private static readonly Dictionary<string, string> LegacyColors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["#F2A65A"] = "orange",
        ["#E8735A"] = "orange",
        ["#6CC3B5"] = "green",
        ["#8E9BFF"] = "purple",
        ["#E58FA8"] = "yellow",
    };

    /// <summary>Colores que se ofrecen al crear una lista nueva (la tinta clara de cada familia).</summary>
    public static IReadOnlyList<string> NewListColors { get; } = Families.Select(f => f.LightInk).ToArray();

    /// <summary>Color neutro para tareas sin lista.</summary>
    public static Color Neutral => IsDark ? Color.FromArgb("#8C8494") : Color.FromArgb("#7A7380");

    public static bool IsDark => Application.Current?.RequestedTheme == AppTheme.Dark;

    public static CategoryColors For(string? hex)
    {
        var family = Find(hex);
        return IsDark
            ? new CategoryColors(Color.FromArgb(family.DarkPastel), Color.FromArgb(family.DarkInk), Color.FromArgb(family.DarkInk))
            : new CategoryColors(Color.FromArgb(family.LightPastel), Color.FromArgb(family.LightInk), Color.FromArgb(family.LightDeep));
    }

    private static Family Find(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return Families[0];
        }

        if (LegacyColors.TryGetValue(hex, out var key))
        {
            return Families.First(f => f.Key == key);
        }

        var exact = Families.FirstOrDefault(f =>
            string.Equals(f.LightInk, hex, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(f.LightPastel, hex, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            return exact;
        }

        // Un color desconocido cae siempre en la misma familia.
        var hash = 0;
        foreach (var c in hex.ToUpperInvariant())
        {
            hash = (hash * 31 + c) & 0x7FFFFFFF;
        }

        return Families[hash % Families.Length];
    }
}
