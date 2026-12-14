using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nido.Core.Abstractions;
using Nido.Core.Entities;

namespace Nido.Infrastructure.Assistant;

/// <summary>
/// Formato de la petición y de la respuesta de <c>generateContent</c> con salida estructurada (JSON).
/// </summary>
/// <remarks>
/// Se arma y se lee con <see cref="JsonNode"/> y <see cref="JsonDocument"/>, sin serialización por
/// reflexión, para que el recorte (trimming) del APK no rompa nada.
/// </remarks>
internal static class GeminiProtocol
{
    public const int MaxTasks = 20;

    public const int MaxOptions = 4;

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es");

    private static readonly Dictionary<string, TaskRepeat> Repeats = new(StringComparer.Ordinal)
    {
        ["none"] = TaskRepeat.None,
        ["daily"] = TaskRepeat.Daily,
        ["weekdays"] = TaskRepeat.Weekdays,
        ["weekly"] = TaskRepeat.Weekly,
        ["monthly"] = TaskRepeat.Monthly,
    };

    /// <summary>Cómo pedir que una tarea se repita (igual en frases y en fotos).</summary>
    private const string RepeatRule =
        "\"repeat\": si la tarea se repite: \"daily\" (todos los días), \"weekdays\" (de lunes a viernes), " +
        "\"weekly\" (cada semana o \"todos los lunes\"; pon en \"due_date\" el primer lunes), \"monthly\" " +
        "(cada mes o \"el 5 de cada mes\"; pon en \"due_date\" el primer día 5). Si no se repite, null.";

    /// <summary>Cómo leer una hora sin "de la mañana" ni "de la tarde" (igual que las reglas locales).</summary>
    private const string HourRule =
        "Una hora de 1 a 6 sin \"de la mañana\" ni \"am\" es de la tarde (\"a las 5\" es 17:00).";

    private static readonly Dictionary<string, AssistantIntent> Intents = new(StringComparer.Ordinal)
    {
        ["create_tasks"] = AssistantIntent.CreateTasks,
        ["log_done"] = AssistantIntent.LogDone,
        ["ask_history"] = AssistantIntent.AskHistory,
        ["save_memory"] = AssistantIntent.SaveMemory,
        ["recall_memory"] = AssistantIntent.RecallMemory,
        ["query_pending"] = AssistantIntent.QueryPending,
        ["edit_task"] = AssistantIntent.EditTask,
        ["delete_tasks"] = AssistantIntent.DeleteTasks,
        ["chat"] = AssistantIntent.Chat,
        ["unknown"] = AssistantIntent.Unknown,
    };

    /// <summary>
    /// Nivel de razonamiento que se pide al modelo. Clasificar una frase no necesita pensar mucho, y el
    /// razonamiento por defecto de los modelos Flash recientes tarda más que el tiempo límite de una
    /// conversación por voz.
    /// </summary>
    public const string ThinkingLevel = "minimal";

    /// <param name="limitThinking">
    /// Si es <c>true</c>, pide <see cref="ThinkingLevel"/>. Se envía <c>false</c> cuando el modelo
    /// configurado no acepta ese ajuste (ver <see cref="IsThinkingConfigRejected"/>).
    /// </param>
    public static JsonObject BuildRequest(string utterance, InterpretationContext context, bool limitThinking = true)
    {
        return WithThinking(BuildRequestCore(utterance, context), limitThinking);
    }

    private static JsonObject WithThinking(JsonObject request, bool limitThinking)
    {
        if (limitThinking)
        {
            request["generationConfig"]!["thinkingConfig"] = new JsonObject { ["thinkingLevel"] = ThinkingLevel };
        }

        return request;
    }

    /// <summary>
    /// <c>true</c> si Gemini rechazó la petición por el ajuste de razonamiento (un modelo que no lo admite).
    /// </summary>
    public static bool IsThinkingConfigRejected(int statusCode, string body) =>
        statusCode == 400 && body.Contains("thinking", StringComparison.OrdinalIgnoreCase);

    private static JsonObject BuildRequestCore(string utterance, InterpretationContext context) => new()
    {
        ["systemInstruction"] = new JsonObject
        {
            ["parts"] = new JsonArray(new JsonObject { ["text"] = SystemInstruction(context) }),
        },
        ["contents"] = new JsonArray(new JsonObject
        {
            ["role"] = "user",
            ["parts"] = new JsonArray(new JsonObject { ["text"] = utterance }),
        }),
        ["generationConfig"] = new JsonObject
        {
            ["temperature"] = 0,
            ["responseMimeType"] = "application/json",
            ["responseSchema"] = ResponseSchema(),
        },
    };

    /// <summary>Instrucciones del sistema: qué significa cada campo y el contexto para resolver fechas y listas.</summary>
    public static string SystemInstruction(InterpretationContext context)
    {
        var today = context.Today;
        var lists = context.ListNames.Count == 0
            ? "(no hay listas)"
            : string.Join(", ", context.ListNames.Select(n => $"\"{n}\""));

        return $"""
            Eres el intérprete de Nido, una app personal de tareas y memoria en español.
            Recibes lo que dijo el usuario (a menudo transcrito por voz, sin signos de puntuación) y
            devuelves solo JSON según el esquema:

            - intent:
              - "create_tasks": quiere agregar tareas o cosas por comprar o hacer. Un elemento en
                "tasks" por cada cosa ("agrega pan y leche" son dos).
              - "log_done": cuenta que YA hizo algo ("ya compré aceite", "pagué la luz"). En "tasks",
                lo que hizo en pocas palabras, sin el verbo ni artículos ("aceite", "luz").
              - "ask_history": pregunta si hizo algo o cuándo ("¿ya compré aceite?", "cuándo regué
                las plantas"). En "query", el objeto en pocas palabras ("aceite").
              - "save_memory": quiere que recuerdes un dato ("recuerda que las llaves están en el
                cajón azul"). En "memory", el dato como una oración completa.
              - "recall_memory": busca un dato guardado ("dónde dejé las llaves"). En "query", las
                palabras clave ("llaves").
              - "query_pending": pregunta qué tiene pendiente ("qué tengo hoy", "qué tengo en compras",
                "qué me falta"). En "list", la lista si la nombra; en "day" (AAAA-MM-DD), el día si lo
                nombra ("hoy", "mañana", "el viernes").
              - "edit_task": quiere cambiar una tarea que ya existe ("cambia pan por pan integral",
                "mueve el dentista al viernes a las 10", "pasa la leche a compras"). En "query", la
                tarea que cambia en pocas palabras ("pan"); en "tasks", UN elemento con lo nuevo:
                "title" con el título nuevo o "" si no cambia, y "list", "due_date" o "due_time" solo
                si cambian.
              - "delete_tasks": quiere borrar o quitar tareas ("borra la leche", "quita pan y huevos de
                compras"). En "tasks", un elemento por tarea, con su título en pocas palabras.
              - "chat": un saludo, una pregunta general o algo que no es ninguna de las anteriores.
                En "reply", tu respuesta en español, amable y breve (una o dos oraciones). Si haces una
                pregunta, pon en "options" hasta 3 respuestas cortas que el usuario podría tocar.
                No inventes datos de sus tareas: para eso están las otras intenciones.
              - "unknown": no se entiende la frase.
            - Si el usuario se refiere a algo dicho antes ("bórrala", "cámbiala para mañana"), usa la
              conversación reciente para saber qué tarea es.
            - Una frase como "ya compré aceite" sin signos de pregunta es "log_done".
            - Títulos de tareas: breves, con mayúscula inicial e incluyendo la acción cuando no es
              una compra ("Llamar al dentista", "Pan").
            - "list": solo si el usuario nombra una lista. Si se parece a una de estas, usa su nombre
              exacto: {lists}.
            - "due_date" (AAAA-MM-DD) y "due_time" (HH:mm, 24 h): siempre que la frase diga un día o
              una hora ("pagar el agua el viernes a las 5" lleva los dos). Hoy es
              {today.ToString("dddd", Spanish)} {today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.
              Un día de la semana es el próximo que llega. {HourRule}
            - {RepeatRule} Al cambiar una tarea ("que se repita cada mes", "que ya no se repita"), pon
              en "repeat" lo nuevo ("none" para que deje de repetirse).
            - No inventes tareas ni datos que el usuario no dijo.
            {RecentConversation(context)}
            """;
    }

    /// <summary>
    /// Lo último que se habló, para entender referencias ("bórrala", "y también huevos"). El chat y
    /// la voz comparten esta conversación.
    /// </summary>
    private static string RecentConversation(InterpretationContext context)
    {
        if (context.RecentTurns is not { Count: > 0 } turns)
        {
            return string.Empty;
        }

        var lines = turns.Select(t => $"  Usuario: {OneLine(t.UserText)}\n  Nido: {OneLine(t.ReplyText)}");
        return "\nConversación reciente (úsala solo para entender a qué se refiere el usuario; " +
               "interpreta únicamente su último mensaje):\n" + string.Join("\n", lines);
    }

    private static string OneLine(string text)
    {
        var line = text.ReplaceLineEndings(" ").Trim();
        return line.Length <= 300 ? line : line[..300] + "…";
    }

    /// <summary>Esquema (subconjunto de OpenAPI 3.0) que Gemini respeta en <c>responseSchema</c>.</summary>
    public static JsonObject ResponseSchema() => new()
    {
        ["type"] = "OBJECT",
        ["properties"] = new JsonObject
        {
            ["intent"] = new JsonObject
            {
                ["type"] = "STRING",
                ["enum"] = new JsonArray([.. Intents.Keys.Select(k => JsonValue.Create(k))]),
            },
            ["tasks"] = TasksSchema(),
            ["query"] = new JsonObject { ["type"] = "STRING", ["nullable"] = true },
            ["memory"] = new JsonObject { ["type"] = "STRING", ["nullable"] = true },
            ["list"] = new JsonObject { ["type"] = "STRING", ["nullable"] = true },
            ["day"] = new JsonObject { ["type"] = "STRING", ["nullable"] = true, ["description"] = "AAAA-MM-DD" },
            ["reply"] = new JsonObject { ["type"] = "STRING", ["nullable"] = true },
            ["options"] = new JsonObject
            {
                ["type"] = "ARRAY",
                ["nullable"] = true,
                ["items"] = new JsonObject { ["type"] = "STRING" },
            },
        },
        ["required"] = new JsonArray("intent", "tasks"),
    };

    private static JsonObject TasksSchema() => new()
    {
        ["type"] = "ARRAY",
        ["items"] = new JsonObject
        {
            ["type"] = "OBJECT",
            ["properties"] = new JsonObject
            {
                ["title"] = new JsonObject { ["type"] = "STRING" },
                ["list"] = new JsonObject { ["type"] = "STRING", ["nullable"] = true },
                ["due_date"] = new JsonObject { ["type"] = "STRING", ["nullable"] = true, ["description"] = "AAAA-MM-DD" },
                ["due_time"] = new JsonObject { ["type"] = "STRING", ["nullable"] = true, ["description"] = "HH:mm" },
                ["repeat"] = new JsonObject
                {
                    ["type"] = "STRING",
                    ["nullable"] = true,
                    ["enum"] = new JsonArray([.. Repeats.Keys.Select(k => JsonValue.Create(k))]),
                },
            },
            ["required"] = new JsonArray("title"),
        },
    };

    /// <summary>Petición para leer las tareas escritas en una foto (pantalla Capturar).</summary>
    public static JsonObject BuildNoteRequest(NoteImage image, InterpretationContext context, bool limitThinking = true) =>
        WithThinking(BuildNoteRequestCore(image, context), limitThinking);

    private static JsonObject BuildNoteRequestCore(NoteImage image, InterpretationContext context) => new()
    {
        ["systemInstruction"] = new JsonObject
        {
            ["parts"] = new JsonArray(new JsonObject { ["text"] = NoteInstruction(context) }),
        },
        ["contents"] = new JsonArray(new JsonObject
        {
            ["role"] = "user",
            ["parts"] = new JsonArray(
                new JsonObject
                {
                    ["inlineData"] = new JsonObject
                    {
                        ["mimeType"] = image.MimeType,
                        ["data"] = Convert.ToBase64String(image.Content.Span),
                    },
                },
                new JsonObject { ["text"] = "Lee las tareas de esta nota." }),
        }),
        ["generationConfig"] = new JsonObject
        {
            ["temperature"] = 0,
            ["responseMimeType"] = "application/json",
            ["responseSchema"] = NoteResponseSchema(),
        },
    };

    /// <summary>Instrucciones para leer una nota: una tarea por cosa escrita, sin inventar.</summary>
    public static string NoteInstruction(InterpretationContext context)
    {
        var today = context.Today;
        var lists = context.ListNames.Count == 0
            ? "(no hay listas)"
            : string.Join(", ", context.ListNames.Select(n => $"\"{n}\""));

        return $"""
            Eres el lector de notas de Nido, una app personal de tareas en español.
            Recibes la foto de una nota escrita a mano o impresa, una lista o una pizarra, y devuelves
            solo JSON según el esquema:

            - intent: "create_tasks" si hay tareas o cosas por hacer o comprar escritas; "unknown" si
              no hay texto legible o lo escrito no son tareas.
            - tasks: un elemento por cada tarea escrita, en el orden de la nota.
            - Títulos breves en español, con mayúscula inicial e incluyendo la acción ("Pagar el recibo
              de luz", "Cita con el dentista"). Completa abreviaturas obvias ("p/" es "para").
            - "list": solo si la tarea encaja claramente en una de estas listas; usa su nombre exacto:
              {lists}.
            - "due_date" (AAAA-MM-DD) y "due_time" (HH:mm, 24 h): solo si la nota los escribe. Hoy es
              {today.ToString("dddd", Spanish)} {today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)};
              una fecha sin año es la próxima vez que llega ese día. "Viernes" es el próximo viernes.
              {HourRule}
            - {RepeatRule}
            - Omite lo que no se pueda leer y lo tachado. No inventes tareas ni datos.
            """;
    }

    /// <summary>Esquema de la lectura de una nota: solo tareas.</summary>
    public static JsonObject NoteResponseSchema() => new()
    {
        ["type"] = "OBJECT",
        ["properties"] = new JsonObject
        {
            ["intent"] = new JsonObject
            {
                ["type"] = "STRING",
                ["enum"] = new JsonArray("create_tasks", "unknown"),
            },
            ["tasks"] = TasksSchema(),
        },
        ["required"] = new JsonArray("intent", "tasks"),
    };

    /// <summary>Extrae la interpretación de la respuesta de <c>generateContent</c>, o <c>null</c> si no es válida.</summary>
    public static UtteranceInterpretation? ParseResponse(string responseBody)
    {
        try
        {
            using var response = JsonDocument.Parse(responseBody);
            if (!response.RootElement.TryGetProperty("candidates", out var candidates)
                || candidates.ValueKind != JsonValueKind.Array
                || candidates.GetArrayLength() == 0
                || !candidates[0].TryGetProperty("content", out var content)
                || !content.TryGetProperty("parts", out var parts)
                || parts.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            // La respuesta puede venir en varias partes, y las de razonamiento ("thought") no son el JSON.
            var text = string.Concat(parts.EnumerateArray()
                .Where(p => p.ValueKind == JsonValueKind.Object
                            && !(p.TryGetProperty("thought", out var thought) && thought.ValueKind == JsonValueKind.True)
                            && p.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
                .Select(p => p.GetProperty("text").GetString()));

            text = text.Trim();
            if (text.StartsWith("```", StringComparison.Ordinal))
            {
                // Por si el modelo envuelve el JSON en un bloque de código.
                text = text.Trim('`').Trim();
                if (text.StartsWith("json", StringComparison.OrdinalIgnoreCase))
                {
                    text = text[4..];
                }
            }

            return text.Length == 0 ? null : ParseInterpretation(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Lee el JSON que generó el modelo (el que sigue <see cref="ResponseSchema"/>).</summary>
    public static UtteranceInterpretation? ParseInterpretation(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || GetString(root, "intent") is not { } intentName
                || !Intents.TryGetValue(intentName, out var intent))
            {
                return null;
            }

            var tasks = new List<InterpretedTask>();
            if (root.TryGetProperty("tasks", out var taskArray) && taskArray.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in taskArray.EnumerateArray().Take(MaxTasks))
                {
                    // Al cambiar una tarea, el título vacío significa "el título no cambia".
                    var title = item.ValueKind == JsonValueKind.Object ? GetString(item, "title") : null;
                    if (title is not null || (intent == AssistantIntent.EditTask && item.ValueKind == JsonValueKind.Object))
                    {
                        tasks.Add(new InterpretedTask(
                            title ?? string.Empty,
                            GetString(item, "list"),
                            ParseDate(GetString(item, "due_date")),
                            ParseTime(GetString(item, "due_time")),
                            GetString(item, "repeat") is { } repeat && Repeats.TryGetValue(repeat, out var value) ? (TaskRepeat?)value : null));
                    }
                }
            }

            var options = new List<string>();
            if (root.TryGetProperty("options", out var optionArray) && optionArray.ValueKind == JsonValueKind.Array)
            {
                options.AddRange(optionArray.EnumerateArray()
                    .Where(o => o.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(o.GetString()))
                    .Select(o => o.GetString()!.Trim())
                    .Take(MaxOptions));
            }

            return new UtteranceInterpretation(
                intent,
                tasks,
                GetString(root, "query"),
                GetString(root, "memory"),
                GetString(root, "list"),
                ParseDate(GetString(root, "day")),
                GetString(root, "reply"),
                options.Count == 0 ? null : options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Mensaje de error de la API ("error.message"), recortado; o el inicio del cuerpo.</summary>
    public static string ErrorMessage(string body)
    {
        const int MaxLength = 160;
        string? message = null;
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("error", out var error)
                && error.ValueKind == JsonValueKind.Object)
            {
                message = GetString(error, "message");
            }
        }
        catch (JsonException)
        {
            // No era JSON: se muestra el inicio del cuerpo.
        }

        message = (message ?? body).ReplaceLineEndings(" ").Trim();
        if (message.Length == 0)
        {
            return "sin detalle";
        }

        return message.Length <= MaxLength ? message : message[..MaxLength] + "…";
    }

    /// <summary>Por qué terminó la respuesta ("SAFETY", "MAX_TOKENS"…), o "sin candidatos".</summary>
    public static string FinishReason(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("candidates", out var candidates)
                && candidates.ValueKind == JsonValueKind.Array
                && candidates.GetArrayLength() > 0
                && candidates[0].ValueKind == JsonValueKind.Object)
            {
                return GetString(candidates[0], "finishReason") ?? "sin motivo";
            }

            return "sin candidatos";
        }
        catch (JsonException)
        {
            return "no era JSON";
        }
    }

    /// <summary>Si un error de la API indica que la clave no sirve (inválida, revocada o sin permiso).</summary>
    public static bool IsKeyRejected(int statusCode, string responseBody) =>
        statusCode is 401 or 403
        || (statusCode == 400 && responseBody.Contains("API_KEY_INVALID", StringComparison.Ordinal));

    private static string? GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.String
        && value.GetString() is { } text
        && !string.IsNullOrWhiteSpace(text)
            ? text.Trim()
            : null;

    private static DateOnly? ParseDate(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static TimeOnly? ParseTime(string? text) =>
        TimeOnly.TryParseExact(text, ["HH:mm", "H:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;
}
