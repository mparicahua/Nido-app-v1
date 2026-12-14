namespace Nido.Core.Entities;

/// <summary>Cada cuánto se repite una tarea. Al marcarla como hecha se crea la siguiente.</summary>
public enum TaskRepeat
{
    /// <summary>No se repite.</summary>
    None = 0,

    /// <summary>Todos los días.</summary>
    Daily = 1,

    /// <summary>De lunes a viernes.</summary>
    Weekdays = 2,

    /// <summary>Cada semana, el mismo día ("todos los lunes").</summary>
    Weekly = 3,

    /// <summary>Cada mes, el mismo día del mes.</summary>
    Monthly = 4,
}
