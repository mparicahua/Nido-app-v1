namespace Nido.Core.Abstractions;

/// <summary>Una foto (de una nota, una pizarra, un papel) para leer las tareas que tiene escritas.</summary>
/// <param name="Content">Bytes de la imagen.</param>
/// <param name="MimeType"><c>image/jpeg</c> o <c>image/png</c>.</param>
public sealed record NoteImage(ReadOnlyMemory<byte> Content, string MimeType)
{
    /// <summary>Tamaño máximo que se envía a leer (la app reduce la foto antes).</summary>
    public const int MaxBytes = 4 * 1024 * 1024;
}

/// <summary>Lo que se leyó en la foto.</summary>
/// <param name="Status">Si se pudo leer; si no, por qué (sin clave, clave inválida, sin red).</param>
/// <param name="Tasks">Las tareas escritas en la nota, en orden.</param>
/// <param name="Detail">Por qué no se pudo leer, si falló (ver <see cref="InterpretationResult.Detail"/>).</param>
public sealed record NoteReadResult(InterpretationStatus Status, IReadOnlyList<InterpretedTask> Tasks, string? Detail = null)
{
    public static NoteReadResult NotConfigured { get; } = new(InterpretationStatus.NotConfigured, []);

    public static NoteReadResult InvalidKey { get; } = new(InterpretationStatus.InvalidKey, []);

    public static NoteReadResult Unavailable { get; } = new(InterpretationStatus.Unavailable, []);
}

/// <summary>Lee las tareas escritas en una foto.</summary>
/// <remarks>
/// La implementación con Gemini vive en Nido.Infrastructure. Leer letra a mano necesita el modelo:
/// sin clave no hay respaldo local. Nunca lanza por fallos del servicio.
/// </remarks>
public interface INoteReader
{
    Task<NoteReadResult> ReadAsync(NoteImage image, InterpretationContext context, CancellationToken cancellationToken = default);
}
