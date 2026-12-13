namespace Nido.Core.Abstractions;

/// <summary>Síntesis de voz del dispositivo (Text-to-Speech).</summary>
public interface ISpeechOutput
{
    /// <summary>Lee el texto en voz alta y termina cuando acaba de hablar. Cancelar lo interrumpe.</summary>
    Task SpeakAsync(string text, CancellationToken cancellationToken = default);
}
