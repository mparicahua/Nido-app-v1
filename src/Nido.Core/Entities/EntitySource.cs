namespace Nido.Core.Entities;

/// <summary>Cómo se originó un dato: útil para métricas y para depurar la captura por voz.</summary>
public enum EntitySource
{
    Manual = 0,
    Voice = 1,
    Assistant = 2,

    /// <summary>Leído de una foto de una nota (pantalla Capturar).</summary>
    Photo = 3,
}
