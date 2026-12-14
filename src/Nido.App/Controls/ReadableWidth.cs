namespace Nido.App.Controls;

/// <summary>
/// En pantallas anchas (tablet, o teléfono acostado) el contenido de la página se queda en una
/// columna centrada de <see cref="MaxContentWidth"/> en vez de estirarse de borde a borde. Se activa
/// para todas las páginas con un estilo implícito (<c>Styles.xaml</c>).
/// </summary>
public static class ReadableWidth
{
    /// <summary>Ancho máximo de la columna de contenido, en unidades independientes del dispositivo.</summary>
    public const double MaxContentWidth = 760;

    /// <summary>Desde este ancho de pantalla se considera tablet (el "sw600dp" de Android).</summary>
    public const double TabletWidth = 600;

    public static readonly BindableProperty IsCenteredProperty = BindableProperty.CreateAttached(
        "IsCentered",
        typeof(bool),
        typeof(ReadableWidth),
        false,
        propertyChanged: OnIsCenteredChanged);

    public static bool GetIsCentered(BindableObject view) => (bool)view.GetValue(IsCenteredProperty);

    public static void SetIsCentered(BindableObject view, bool value) => view.SetValue(IsCenteredProperty, value);

    /// <summary>Margen a cada lado para que el contenido no pase de <see cref="MaxContentWidth"/>.</summary>
    public static double SideMargin(double width) =>
        width > MaxContentWidth ? Math.Floor((width - MaxContentWidth) / 2) : 0;

    /// <summary>Ancho que le queda al contenido.</summary>
    public static double ContentWidth(double width) => Math.Min(width, MaxContentWidth);

    private static void OnIsCenteredChanged(BindableObject bindable, object oldValue, object newValue)
    {
        if (bindable is not Page page)
        {
            return;
        }

        page.SizeChanged -= OnSizeChanged;
        if ((bool)newValue)
        {
            page.SizeChanged += OnSizeChanged;
            Apply(page);
        }
    }

    private static void OnSizeChanged(object? sender, EventArgs e)
    {
        if (sender is Page page)
        {
            Apply(page);
        }
    }

    private static void Apply(Page page)
    {
        if (page.Width <= 0)
        {
            return;
        }

        var side = SideMargin(page.Width);
        if (Math.Abs(page.Padding.Left - side) > 0.5)
        {
            page.Padding = new Thickness(side, page.Padding.Top, side, page.Padding.Bottom);
        }
    }
}
