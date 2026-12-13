using System.Globalization;
using System.Text;

namespace Nido.Core.Common;

/// <summary>
/// Normaliza texto para búsquedas tolerantes: minúsculas, sin tildes y con espacios colapsados.
/// "  ¿Compré ACEITE  de oliva? " → "¿compre aceite de oliva?". La ñ se conserva.
/// </summary>
public static class TextNormalizer
{
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        var previousWasSpace = true; // ignora espacios iniciales

        foreach (var c in text.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                if (!previousWasSpace)
                {
                    builder.Append(' ');
                }

                previousWasSpace = true;
                continue;
            }

            previousWasSpace = false;

            // La ñ es una letra propia del español ("año" ≠ "ano"): se conserva.
            if (c is 'ñ' or 'Ñ')
            {
                builder.Append('ñ');
                continue;
            }

            // Mitades de un par sustituto (p. ej. emojis): se copian tal cual.
            if (char.IsSurrogate(c))
            {
                builder.Append(c);
                continue;
            }

            foreach (var part in c.ToString().Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(part) != UnicodeCategory.NonSpacingMark)
                {
                    builder.Append(char.ToLowerInvariant(part));
                }
            }
        }

        return builder.ToString();
    }
}
