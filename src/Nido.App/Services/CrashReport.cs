namespace Nido.App.Services;

/// <summary>
/// Guarda el último error que cerró la app (o que detuvo el orbe) para mostrarlo al volver a abrirla.
/// </summary>
/// <remarks>
/// Nido es una app personal: sin depurador conectado, ver el tipo, el mensaje y dónde ocurrió en la
/// pantalla del celular es la forma de saber por qué se cerró.
/// </remarks>
internal static class CrashReport
{
    private const string FileName = "ultimo-error.txt";

    private static int _installed;

    private static string FilePath => Path.Combine(FileSystem.AppDataDirectory, FileName);

    /// <summary>Escucha los errores no controlados. Se llama una sola vez al arrancar.</summary>
    public static void Install()
    {
        if (Interlocked.Exchange(ref _installed, 1) == 1)
        {
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) => Save(e.ExceptionObject as Exception, "La app se cerró");
#if ANDROID
        Android.Runtime.AndroidEnvironment.UnhandledExceptionRaiser += (_, e) => Save(e.Exception, "La app se cerró");
#endif
    }

    /// <summary>Anota un error; si ya había uno sin mostrar, se queda el más reciente.</summary>
    public static void Save(Exception? exception, string what)
    {
        if (exception is null)
        {
            return;
        }

        try
        {
            File.WriteAllText(FilePath, $"{what} el {DateTime.Now:dd/MM HH:mm}.\n{Summarize(exception)}");
        }
        catch (IOException)
        {
            // Si no se puede escribir, no hay nada más que hacer: la app ya está fallando.
        }
        catch (UnauthorizedAccessException)
        {
            // Igual que arriba.
        }
    }

    /// <summary>Devuelve el último error anotado y lo borra, o <c>null</c> si no hubo ninguno.</summary>
    public static string? TakeLast()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return null;
            }

            var text = File.ReadAllText(FilePath);
            File.Delete(FilePath);
            return text;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Tipo, mensaje y las primeras líneas de la pila que son de Nido (dónde pasó).</summary>
    private static string Summarize(Exception exception)
    {
        var inner = exception is AggregateException { InnerException: { } first } ? first : exception;
        var whereInNido = (inner.StackTrace ?? string.Empty)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => line.Contains("Nido.", StringComparison.Ordinal))
            .Take(3);
        return string.Join('\n', new[] { $"{inner.GetType().Name}: {inner.Message}" }.Concat(whereInNido));
    }
}
