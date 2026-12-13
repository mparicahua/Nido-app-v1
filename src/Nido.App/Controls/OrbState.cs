namespace Nido.App.Controls;

/// <summary>Estados visuales del orbe de voz.</summary>
public enum OrbState
{
    /// <summary>En reposo: respira despacio.</summary>
    Idle,

    /// <summary>Escuchando: se agita al ritmo de la voz.</summary>
    Listening,

    /// <summary>Pensando: gira con un anillo de progreso.</summary>
    Thinking,

    /// <summary>Hablando: pulsa con cadencia de habla.</summary>
    Speaking,
}
