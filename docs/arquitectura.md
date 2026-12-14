# Arquitectura de Nido

Nido es una app personal de tareas y memoria por voz. Este documento describe cómo está construida
(fases 0 y 1), el modelo de datos local, el asistente (Gemini con respaldo por reglas), la
conversación por voz y el plan para sincronizar con Supabase más adelante.

- [1. Capas](#1-capas)
- [2. Proyectos](#2-proyectos)
- [3. Modelo de datos](#3-modelo-de-datos)
- [4. El historial: "¿ya compré aceite?"](#4-el-historial-ya-compré-aceite)
- [5. El asistente: entender y confirmar](#5-el-asistente-entender-y-confirmar)
- [6. Voz](#6-voz)
- [7. Plan de sincronización con Supabase](#7-plan-de-sincronización-con-supabase)
- [8. Decisiones de diseño](#8-decisiones-de-diseño)
- [9. Hoja de ruta](#9-hoja-de-ruta)

---

## 1. Capas

Clean Architecture con una regla simple: **las dependencias apuntan hacia el dominio**.

```mermaid
flowchart LR
    App["Nido.App<br/>MAUI · MVVM · SkiaSharp"] --> Core
    App --> Infra
    Infra["Nido.Infrastructure<br/>SQLite (sqlite-net-pcl) · Gemini (HTTP)"] --> Core
    Tests["Nido.Tests<br/>xUnit"] --> Core
    Tests --> Infra
    Core["Nido.Core<br/>Entidades · Casos de uso · Puertos"]
```

| Capa | Conoce a | No conoce a |
|---|---|---|
| **Core** | Solo la BCL de .NET | SQLite, MAUI, Supabase, Gemini |
| **Infrastructure** | Core | MAUI |
| **App** | Core, Infrastructure (solo para registrar DI) | Detalles de SQL |

- **Core** define *qué* hace Nido: entidades con sus reglas, casos de uso y las interfaces
  (puertos) que necesita: `ITaskRepository`, `ICompletionHistoryRepository`, `IAssistant`,
  `IUtteranceInterpreter`, `IApiKeyStore`, `ISpeechInput`, `ISpeechOutput`…
- **Infrastructure** define *cómo*: implementa los puertos con SQLite y el intérprete con Gemini
  (`HttpClient` + `System.Text.Json`, sin SDK). Más adelante aquí vivirá el cliente de Supabase.
- **App** es la presentación: páginas XAML, ViewModels (CommunityToolkit.Mvvm) y el orbe animado.
  También implementa los puertos que dependen del dispositivo: el reconocimiento de voz nativo de
  Android (`Platforms/Android/Voice`), la síntesis de voz y el almacén seguro de la clave de Gemini
  (`SecureStorage`).
  Los ViewModels solo hablan con casos de uso, nunca con repositorios ni SQL.

El tiempo se inyecta como `TimeProvider` (BCL) en todos los casos de uso, por lo que las pruebas
controlan el reloj con `FakeTimeProvider` y no dependen de la hora real ni de la zona horaria de la
máquina.

## 2. Proyectos

```
src/
  Nido.Core/
    Entities/          Entity (base), TaskItem, TaskList, CompletionEvent, MemoryNote
    Abstractions/      Puertos: repositorios, IAssistant, IUtteranceInterpreter, IApiKeyStore,
                       ISpeechInput, ISpeechOutput; TaskProposal
    UseCases/          Tasks/ Lists/ History/ Memories/ Assistant/ Voice/ Settings/
    Common/            TextNormalizer, IdGenerator (UUID v7), RelativeTime, QuestionTermExtractor
  Nido.Infrastructure/
    Persistence/       NidoDatabase, RecordMapper
      Records/         Filas de SQLite (DTOs con atributos de sqlite-net)
      Repositories/    Implementaciones Sqlite*Repository
      Migrations/      SchemaMigrator + V1InitialSchema, V2TaskRepeat (SQL explícito)
    Assistant/         GeminiUtteranceInterpreter, GeminiProtocol (petición y esquema JSON), GeminiOptions
    Seeding/           DemoDataSeeder (datos de la fase 0)
    DependencyInjection.cs
  Nido.App/
    Views/             TodayPage, TalkPage, ListsPage, ListDetailPage, AssistantPage,
                       ConfirmTasksPage, SettingsPage (Perfil), TaskRowView
    ViewModels/        Un ViewModel por pantalla + modelos de fila; CategoryPalette
    Controls/          BottomNav (barra inferior con el micrófono), OrbView (SKCanvasView) y
                       OrbRenderer (dibujo puro con SkiaSharp)
    Resources/Styles/  Colors.xaml (fijos), LightTheme.xaml / DarkTheme.xaml, Styles.xaml
    Services/          AppInitializer, ThemeService, IDialogService, INavigationService, SecureApiKeyStore
      Voice/           MauiSpeechOutput (TTS), UnsupportedSpeechInput
    Platforms/Android/
      Voice/           AndroidSpeechInput + SpeechListener (SpeechRecognizer nativo)
tests/
  Nido.Tests/          Pruebas de dominio, casos de uso (dobles en memoria) e integración con SQLite real
```

### Pantallas

| Pantalla | Qué muestra | Datos |
|---|---|---|
| **Hoy** | Saludo, titular del día, los próximos 7 días, "Resumen de Nido" (se puede escuchar), filtro por lista y agenda con la línea "Ahora" | `GetTodayUseCase`, `GetWeekUseCase` |
| **Hablar** | Pantalla oscura que empieza a escuchar al abrirse: lo que dijiste en grande, orbe, respuesta de Nido, sugerencias; ✕ vuelve, ✓ abre la conversación | **Voz real**: reconocimiento nativo de Android y síntesis de voz; respuesta de `NidoAssistant` |
| **Listas** | "Tus listas": tarjetas pastel por categoría con sus pendientes; detalle con casillas por sección y alta de elementos | SQLite |
| **Nido (chat)** | Conversación escrita con Nido, con micrófono para pasar a la voz | `NidoAssistant` (Gemini o reglas locales) |
| **Semana** | Se abre tocando un día de la tira de "Hoy": lunes a domingo, tareas y eventos del calendario del teléfono, aviso de choques con "Mover a las …" o "Dejarlo así" | `GetWeekAgendaUseCase`, `ICalendarReader`, `RescheduleTaskUseCase` |
| **Confirmar** | "Entendí N tareas": lo que Nido entendió, editable, antes de guardarlo | `TaskProposal` → `ApplyTaskProposalUseCase` |
| **Perfil** | El día en números, tema (Claro, Oscuro, Auto), clave de Gemini y privacidad | `SecureStorage`, `Preferences` |

La barra inferior (Hoy, Listas, micrófono, Nido, Perfil) es propia (`Controls/BottomNav`): la de
Shell no admite el botón central elevado del diseño. El diseño trae además "Capturar" (fotos),
que todavía no existe; su lugar lo ocupa Perfil.

El orbe se dibuja en `OrbRenderer`, que no depende de MAUI. Su contorno es un círculo deformado por
tres ondas senoidales; cada estado (`Idle`, `Listening`, `Thinking`, `Speaking`) cambia amplitud,
velocidad, respiración y brillo, y los parámetros se interpolan para que las transiciones sean
suaves.

![Estados del orbe](img/orbe-estados.png)

## 3. Modelo de datos

### Convenciones (comunes a todas las tablas)

| Columna | SQLite | Postgres (Supabase) | Notas |
|---|---|---|---|
| `id` | `TEXT` PK | `uuid` PK | **UUID v7** generado en el dispositivo (`Guid.CreateVersion7`). Ordenado por tiempo: índices compactos y sin colisiones entre dispositivos. |
| `created_at` | `INTEGER` | `timestamptz` | Milisegundos Unix UTC. |
| `updated_at` | `INTEGER` | `timestamptz` | Se actualiza en **toda** mutación del dominio (`Entity.Touch`). Nunca retrocede. Resuelve conflictos (last-write-wins). |
| `deleted_at` | `INTEGER NULL` | `timestamptz NULL` | **Borrado lógico**. Las consultas filtran `deleted_at IS NULL`. La fila se conserva para que la eliminación también se sincronice. |
| `is_dirty` | `INTEGER` (0/1) | — (solo local) | Outbox: `1` = cambio local pendiente de subir. Cada escritura del repositorio lo deja en 1. |
| `user_id` | — | `uuid` → `auth.users` | Solo en Supabase, para RLS. Localmente hay un único usuario. |

Nombres de tablas y columnas en `snake_case` para que el esquema sea idéntico en SQLite y Postgres.
Los enums se guardan como `INTEGER` con valores explícitos en C# (nunca se reordenan).

### `task_lists` — listas ("Compras", "Casa"…)

| Columna | Tipo | Descripción |
|---|---|---|
| `id`, `created_at`, `updated_at`, `deleted_at`, `is_dirty` | | Comunes |
| `name` | TEXT | Nombre visible (máx. 60). Único sin distinguir mayúsculas ni tildes (regla del caso de uso). |
| `icon` | TEXT | Emoji. |
| `color_hex` | TEXT | `#RRGGBB`, en mayúsculas. |
| `sort_order` | INTEGER | Orden en pantalla. |

### `tasks` — tareas y elementos de lista

| Columna | Tipo | Descripción |
|---|---|---|
| `id`, `created_at`, `updated_at`, `deleted_at`, `is_dirty` | | Comunes |
| `list_id` | TEXT NULL | Lista a la que pertenece (sin FK en SQLite, ver §7). |
| `title` | TEXT | Texto visible (máx. 200). |
| `normalized_title` | TEXT | Minúsculas, sin tildes (conserva la ñ), espacios colapsados. Para búsquedas. |
| `notes` | TEXT NULL | Notas libres. |
| `due_at` | INTEGER NULL | Fecha límite. |
| `status` | INTEGER | `0` pendiente · `1` hecha. |
| `completed_at` | INTEGER NULL | Última vez que se marcó como hecha (estado actual). |
| `source` | INTEGER | `0` manual · `1` voz · `2` asistente · `3` foto. |
| `repeat` | INTEGER | `0` no se repite · `1` diaria · `2` de lunes a viernes · `3` semanal · `4` mensual (migración V2). |

Índices: `(list_id)` y `(status, due_at)` parciales sobre filas activas; `(updated_at)`; `(is_dirty)` parcial.

### `completion_events` — historial (append-only)

Cada vez que una tarea se marca como hecha **o se reabre** se inserta un evento. La tarea guarda el
estado actual; el historial guarda todo lo que pasó.

| Columna | Tipo | Descripción |
|---|---|---|
| `id`, `created_at`, `updated_at`, `deleted_at`, `is_dirty` | | Comunes |
| `task_id` | TEXT | Tarea afectada. |
| `list_id` | TEXT NULL | Lista de la tarea en ese momento. |
| `kind` | INTEGER | `0` hecha · `1` reabierta. |
| `title_snapshot` | TEXT | Título **en el momento del evento**: la respuesta sigue siendo correcta si la tarea se renombra o se borra. |
| `normalized_title` | TEXT | Versión normalizada para buscar. |
| `occurred_at` | INTEGER | Cuándo ocurrió el hecho. |
| `source` | INTEGER | Igual que en `tasks`. |

Índices: `(task_id, occurred_at)`, `(occurred_at)`, `(updated_at)`, `(is_dirty)` parcial.

### `memory_notes` — recuerdos

Cosas que no son tareas: "las llaves de repuesto están en el cajón azul".

| Columna | Tipo | Descripción |
|---|---|---|
| `id`, `created_at`, `updated_at`, `deleted_at`, `is_dirty` | | Comunes |
| `content` | TEXT | Texto (máx. 2000). |
| `normalized_content` | TEXT | Para búsquedas. |
| `source` | INTEGER | Igual que en `tasks`. |

### `sync_state` — marcas de agua (reservada)

| Columna | Tipo | Descripción |
|---|---|---|
| `table_name` | TEXT PK | Tabla sincronizada. |
| `last_pulled_at` | INTEGER NULL | Último `server_updated_at` descargado. |
| `last_pushed_at` | INTEGER NULL | Último envío exitoso (diagnóstico). |

### Migraciones

`SchemaMigrator` usa `PRAGMA user_version`: cada migración es una lista de sentencias SQL que se
aplica dentro de una transacción y sube la versión. **Las migraciones publicadas no se editan**;
cualquier cambio de esquema es una migración nueva (`V2…`) agregada al final de la lista.

## 4. El historial: "¿ya compré aceite?"

```mermaid
sequenceDiagram
    actor U as Usuario
    participant VM as AssistantViewModel
    participant A as IAssistant (NidoAssistant)
    participant UC as AskLastCompletionUseCase
    participant R as ICompletionHistoryRepository
    U->>VM: "¿Ya compré aceite?"
    VM->>A: ReplyAsync(texto)
    A->>A: intención AskHistory, query "aceite" (Gemini o reglas)
    A->>UC: ExecuteAsync("aceite")
    UC->>UC: QuestionTermExtractor → "aceite"
    UC->>R: FindByTitleAsync("aceite")
    R-->>UC: eventos (más reciente primero)
    UC-->>A: Done · último "hecho" hace 3 días
    A-->>VM: "Sí. Marcaste «Aceite de oliva» como hecho hace 3 días (jueves 10 de diciembre)."
```

Reglas:

1. Se busca el **último evento `Completed`** cuyo título contiene el término.
2. Si después hay un `Reopened` **de la misma tarea**, la respuesta es "lo hiciste, pero lo volviste
   a marcar como pendiente" (`ReopenedSince`).
3. Si no hay eventos, `NeverDone`.

Completar o reabrir escribe la tarea y su evento en **una sola transacción**
(`ITaskRepository.UpdateWithEventAsync`), así nunca hay una tarea hecha sin su registro.

`QuestionTermExtractor` es una heurística (quita palabras vacías y verbos comunes). Con Gemini, el
modelo ya devuelve el término limpio en `query`; la heurística queda para las reglas locales.

## 5. El asistente: entender y confirmar

`NidoAssistant` (Core) separa **entender** de **hacer**:

1. **Entender**: `IUtteranceInterpreter` convierte la frase en una `UtteranceInterpretation`
   estructurada (intención, tareas, consulta, recuerdo). La implementación es
   `GeminiUtteranceInterpreter` (Infrastructure). Si no hay clave, no hay red, Gemini tarda más de
   15 s (o se corta la conexión) o responde algo inválido, devuelve un estado (`NotConfigured`, `InvalidKey`, `Unavailable`)
   y el asistente usa `RuleBasedInterpreter`, que entiende las frases frecuentes sin red.
2. **Hacer**: el asistente resuelve la intención con los casos de uso de siempre. Preguntas y
   recuerdos se responden al momento. **Tareas nuevas y cosas hechas no se guardan solas**: se
   devuelven como `TaskProposal` y la pantalla **Confirmar** ("Entendí 3 tareas") permite corregir
   el texto o quitar elementos antes de que `ApplyTaskProposalUseCase` los guarde.
3. **Recordar la conversación**: chat y voz son la misma conversación. `ConversationMemory`
   guarda hasta 6 intercambios de los últimos 30 minutos y `GeminiProtocol` los incluye en la
   instrucción, así «agrégale también huevos» o «bórrala» se entienden por lo dicho antes. En la
   app, `ConversationService` guarda los mensajes: lo que dices por voz aparece en el chat y al
   revés. Solo corre un turno a la vez, sea escrito o de voz.

```mermaid
sequenceDiagram
    actor U as Usuario
    participant VM as TalkViewModel
    participant A as NidoAssistant
    participant G as IUtteranceInterpreter (Gemini)
    participant C as ConfirmTasksPage
    participant UC as ApplyTaskProposalUseCase
    U->>VM: "agrega pan, leche y huevos a compras"
    VM->>A: ReplyAsync(texto, Voice)
    A->>G: InterpretAsync(texto, listas + fecha de hoy)
    G-->>A: create_tasks · [Pan, Leche, Huevos] · lista "Compras"
    A-->>VM: "Entendí 3 tareas…" + TaskProposal
    VM->>C: ReviewProposalAsync(propuesta)
    U->>C: corrige / desmarca · Guardar
    C->>UC: ExecuteAsync(confirmadas)
    UC-->>VM: "Listo: guardé 3 tareas."
```

### Salida estructurada de Gemini

Se llama a `models/{modelo}:generateContent` con `responseMimeType: application/json` y un
`responseSchema`, así Gemini solo puede responder con esta forma:

```json
{
  "intent": "create_tasks | log_done | ask_history | save_memory | recall_memory | query_pending | edit_task | delete_tasks | chat | unknown",
  "tasks": [{ "title": "Pan", "list": "Compras", "due_date": "2026-12-14", "due_time": "18:30" }],
  "query": "aceite",
  "memory": "Las llaves están en el cajón azul",
  "list": "Compras",
  "day": "2026-12-14",
  "reply": "¡Hola! ¿Qué hacemos hoy?",
  "options": ["Ver mis pendientes"]
}
```

- Las instrucciones del sistema incluyen la **fecha de hoy** (para "mañana", "el viernes"), los
  **nombres de las listas** (para asignar "al súper" a la lista correcta) y las **últimas frases
  de la conversación** (hasta 6 de los últimos 30 minutos, para entender "bórrala"). No se envían
  la lista de tareas, el historial ni los recuerdos; solo lo que ya se dijo en la conversación.
- La respuesta se lee con `JsonDocument` sin confiar en ella: intención desconocida, fechas
  inválidas o títulos vacíos se descartan, y hay un máximo de 20 tareas.
- El modelo por defecto es `gemini-flash-latest` (alias del Flash vigente); se cambia en
  `GeminiOptions`. Temperatura 0 para respuestas estables.
- Se usa la API REST con `HttpClient` y `JsonNode`, sin SDK ni serialización por reflexión: no
  agrega dependencias y es seguro con el recorte del APK.

### "Ya compré aceite": registrar lo hecho

Una frase en pasado (`log_done`) **no es una pregunta**: se registra lo hecho hoy, con confirmación.

| Caso | Propuesta | Ejemplo de respuesta |
|---|---|---|
| Hay una tarea pendiente que coincide | `CompleteExisting`: marcarla como hecha | "¿Marco «Aceite de oliva» como hecho hoy? La última vez fue hace un mes." |
| No hay ninguna pendiente | `LogDoneNew`: crearla ya hecha (tarea + evento en una transacción, `AddWithEventAsync`) | "No tenías «Luz» pendiente. ¿Lo registro como hecho hoy?" |
| Varias cosas | Una por cada una | "Entendí 2 cosas hechas: pan y leche. ¿Las marco como hechas hoy?" |

Por voz no hay signos de interrogación y la entonación se pierde: "ya compré aceite" puede ser una
pregunta. Por eso siempre se confirma, y la confirmación dice **cuándo fue la última vez**: si era
una pregunta, la respuesta ya está ahí y basta con cancelar. Con signos de pregunta ("¿ya compré
aceite?"), con "cuándo…", "la última vez…" o "… o no", es `ask_history`.

La coincidencia busca tareas **pendientes** cuyo título normalizado contiene el término
(`FindPendingByTitleAsync`); gana el título exacto y, si no, el más corto.

### Consultar, cambiar y borrar

| Intención | Qué hace | Ejemplo |
|---|---|---|
| `query_pending` | Responde al momento con lo pendiente de una lista (`list`), de un día (`day`, hoy incluye lo atrasado) o todo. El chat muestra **casillas**: tocarlas marca la tarea como hecha o la reabre | "Tienes 2 pendientes en Compras: pan y leche." |
| `edit_task` | Busca la tarea (`query`) entre las pendientes y propone `Update` con título, lista o fecha nuevos. Si solo cambia la hora, conserva el día | "¿Cambio «Pan»? Se llamará «Pan integral»." |
| `delete_tasks` | Propone `Delete` (borrado lógico) para cada tarea que encuentra y dice cuáles no | "¿Borro 2 tareas: pan y leche?" |
| `chat` | Gemini responde con sus palabras (`reply`) y, si pregunta algo, con **opciones** que se tocan en el chat | "¡Hola! ¿En qué te ayudo?" |

Cambiar y borrar pasan por la misma confirmación que crear: nada se modifica hasta que el usuario
toca Guardar o Borrar. Cuando Nido no entiende, el chat ofrece opciones para empezar.

### La clave de Gemini

- **Nunca está en el repositorio.** Hay dos orígenes, y el del usuario gana:
  1. **Compilación (por defecto, opcional):** el CI pasa el secreto de GitHub `GEMINI_API_KEY`
     como variable de entorno `NIDO_GEMINI_API_KEY`, y `Nido.App.csproj` la incrusta como
     `AssemblyMetadata` (`BuildDefaults.GeminiApiKey`). Sin el secreto, la app compila igual y
     usa reglas locales. Compilando en local, se puede exportar la misma variable.
  2. **Usuario:** la pega en **Ajustes** y `SecureApiKeyStore` la guarda con `SecureStorage`
     (cifrada con una clave del Android Keystore; la app tiene `allowBackup=false`, así que no va
     a respaldos). "Borrar mi clave" vuelve a la de compilación.
- Ojo: una clave incrustada en el APK **se puede extraer** de él. Conviene restringirla en Google
  Cloud (solo la API de Gemini y, si se quiere, solo esta app Android) y no compartir el APK
  públicamente; la clave del usuario en `SecureStorage` no tiene ese problema.
- Viaja solo en la cabecera `x-goog-api-key` hacia `generativelanguage.googleapis.com`, nunca en la
  URL ni en los registros.
- Si Gemini la rechaza (401/403 o `API_KEY_INVALID`), la respuesta usa las reglas y avisa:
  "Tu clave de Gemini no funcionó…".
- `ManageApiKeyUseCase` valida que lo pegado parezca una clave y muestra solo sus últimos 4
  caracteres.
- Más adelante, con Supabase, la llamada a Gemini puede pasar a una función del servidor para que
  la clave no esté ni en el teléfono (§7, Credenciales).

### Reglas locales (sin clave)

`RuleBasedInterpreter` trabaja por palabras (forma original para los títulos, normalizada para
comparar) y entiende:

| Frase | Intención |
|---|---|
| "agrega/añade/anota/pon pan, leche y huevos a compras" · "… a la lista del súper" | Varias tareas, con lista |
| "tengo que / hay que / necesito / recuérdame llamar al dentista mañana" | Una tarea, con día y hora (hoy, mañana, pasado mañana, "el viernes", "el 24 de diciembre", "a las 5", "a las 8 de la mañana"); de 1 a 6 sin "de la mañana" es de la tarde |
| "ya compré aceite" · "pagué la luz" · "ya me tomé la pastilla" | Registrar lo hecho |
| "¿ya compré aceite?" · "cuándo pagué la luz" | Pregunta al historial |
| "recuerda que…" · "anota que…" | Guardar un recuerdo |
| "¿dónde…?" · "¿cuál…?" | Buscar un recuerdo |

## 6. Voz

Fase 1: Nido escucha y responde en voz alta.

```mermaid
sequenceDiagram
    actor U as Usuario
    participant VM as TalkViewModel
    participant UC as VoiceTurnUseCase
    participant In as ISpeechInput (AndroidSpeechInput)
    participant A as IAssistant
    participant Out as ISpeechOutput (MauiSpeechOutput)
    U->>VM: toca el orbe
    VM->>UC: ListenAndReplyAsync(progress)
    UC->>In: IsAvailable · EnsurePermissionAsync
    UC->>In: ListenAsync
    In-->>VM: Listening (nivel de voz, texto parcial)
    In-->>UC: "¿ya compré aceite?"
    UC-->>VM: Thinking
    UC->>A: ReplyAsync(texto, Voice)
    A-->>UC: respuesta
    UC-->>VM: Speaking
    UC->>Out: SpeakAsync(respuesta)
    UC-->>VM: Idle
```

### Diseño

- **El flujo está en Core** (`VoiceTurnUseCase`) y depende solo de puertos. Así se prueba sin
  dispositivo: fases en orden, permiso denegado, silencio, errores del reconocedor, cancelación.
- **Reconocimiento**: `AndroidSpeechInput` usa `android.speech.SpeechRecognizer` directamente, y no
  un paquete de terceros, porque así se obtienen:
  - resultados **parciales** (el texto aparece mientras hablas);
  - el **nivel de la voz** (`onRmsChanged`, de −2 a 10 dB normalizado a 0–1), que anima el orbe en
    tiempo real.
  El reconocedor se crea, usa y destruye en el hilo principal, como exige Android. Idioma: el
  español del teléfono (p. ej. `es-PE`) o `es-419` si el teléfono no está en español.
- **Síntesis**: `MauiSpeechOutput` usa `TextToSpeech` de MAUI y elige una voz en español: primero la
  del país del teléfono, luego PE, US, MX, CO, ES. La síntesis no informa volumen, así que el orbe
  pulsa con una cadencia parecida a la del habla mientras Nido responde.
- **Permisos**: `RECORD_AUDIO` en el manifiesto y petición en tiempo de ejecución la primera vez.
  En `<queries>` se declaran los servicios de reconocimiento y de síntesis: desde Android 11, sin
  eso la app no los "ve". El reconocimiento lo hace el servicio de voz del sistema; el permiso de
  Internet existe solo para Gemini (§5).
- **Lo que se crea por voz** se guarda con `source = Voice` (el asistente recibe el canal).

### Avisos de recordatorio

Cada tarea pendiente con fecha y hora en el futuro tiene un aviso del teléfono a esa hora.

- **Qué avisar** lo decide `SyncRemindersUseCase` (Core): las pendientes con hora en los próximos
  60 días, las 50 más próximas (Android limita las alarmas por app). Si el usuario apaga los
  avisos en Perfil, se cancelan todos.
- **Cómo** lo hace `IReminderScheduler`; en Android, `AndroidReminderScheduler`: una alarma de
  `AlarmManager` por tarea que, a la hora, dispara `ReminderReceiver` y muestra una notificación
  en el canal "Recordatorios". Lo programado se guarda en el teléfono para cancelar lo que sobra
  y para que `ReminderBootReceiver` lo reprograme al reiniciar.
- **Cuándo** se sincroniza (`ReminderService`, App): al abrir la app, al salir de ella y después de
  confirmar tareas. Así un aviso no suena por una tarea que ya se hizo o se borró.
- **Permisos**: `POST_NOTIFICATIONS` se pide una vez, la primera vez que hay un aviso que programar
  (Android 13+). `SCHEDULE_EXACT_ALARM` permite la hora exacta; sin él (Android 14+ puede negarlo),
  el aviso llega con unos minutos de margen. `RECEIVE_BOOT_COMPLETED` para reprogramar al reiniciar.

### Tareas que se repiten

Una tarea puede repetirse (`TaskRepeat`, columna `repeat` desde la migración V2): todos los días,
de lunes a viernes, cada semana o cada mes.

- **Al marcarla como hecha** (`CompleteTaskUseCase` o el asistente) se crea una tarea nueva,
  pendiente, con la próxima fecha (`TaskItem.NextOccurrence`). La hecha queda en el historial como
  cualquier otra, así "¿cuándo saqué la basura?" sigue funcionando.
- **La próxima fecha** la calcula `TaskRepeatRules.NextDue`: avanza desde la fecha de la tarea hasta
  la primera que aún no pasó (si se atrasó dos semanas, no deja dos pendientes). Conserva la hora;
  las mensuales conservan el día del mes y caen el último día si el mes es más corto.
- **Se dice** con la voz, en Capturar o al editar: "todos los lunes", "cada día", "de lunes a
  viernes", "el 5 de cada mes", "que ya no se repita". Gemini devuelve `repeat`; las reglas locales
  entienden las mismas frases.

### Resumen de la mañana

Un aviso diario, a la hora que el usuario elige en Perfil (7:30 por defecto, se puede apagar), con
lo atrasado y lo que vence hoy.

- **Qué dice** lo arma `MorningSummaryUseCase` (Core) en el momento del aviso, así nunca muestra
  tareas viejas: "Hoy tienes 3 tareas (1 atrasada)" y una línea por tarea con su hora.
- **Cómo**: `IMorningSummaryScheduler`; en Android, `MorningSummaryAlarm` programa solo la próxima
  alarma y `MorningSummaryReceiver` muestra la notificación (canal "Resumen de la mañana") y
  programa la del día siguiente. `ReminderBootReceiver` la reprograma al reiniciar.

### Semana y choques con el calendario

La pantalla Semana junta las tareas con hora de Nido y los eventos del calendario del teléfono.

- **Calendario**: `ICalendarReader` (Core). En Android, `AndroidCalendarReader` lee
  `CalendarContract.Instances` (ya expande los eventos que se repiten), **solo lectura**: Nido nunca
  escribe en el calendario. Se activa con el interruptor "Ver mi calendario", que pide el permiso
  `READ_CALENDAR`; sin permiso la Semana muestra solo las tareas.
- **Choques**: una tarea con hora ocupa 30 minutos (`ScheduleRules.TaskDuration`). Choca si empieza
  dentro de un evento con hora; los de todo el día no chocan.
- **Hueco sugerido**: `ScheduleRules.SuggestSlot` busca, entre 7:00 y 22:00 y nunca en el pasado,
  el hueco libre de al menos 30 minutos justo antes del evento (como mucho una hora antes); si no
  hay, el primero después. "Mover a las …" cambia la hora con `RescheduleTaskUseCase` y reprograma
  el aviso. "Dejarlo así" oculta ese choque mientras la tarea siga a la misma hora.

### Capturar (texto o foto de una nota)

- **Qué hace**: `CaptureTasksUseCase` (Core) saca tareas de un texto pegado o de la foto de una
  nota, y no guarda nada. La pantalla muestra "Encontré N tareas"; el usuario desmarca o corrige y
  las agenda con `ApplyTaskProposalUseCase` (`source = Manual` para texto, `Photo` para foto).
- **Texto**: con Gemini si hay clave; si no, cada línea es una tarea (se quitan viñetas y números)
  y las reglas locales reconocen listas, días y horas. Si Gemini falla con un texto, Capturar lo lee
  sin Gemini y dice el motivo, para revisar fechas y horas.
- **Foto**: `INoteReader`; en Android, `GeminiNoteReader` envía la imagen (máx. 4 MB, la app la
  reduce a 1600 px) y Gemini devuelve las tareas con el mismo esquema. Sin clave no se puede leer
  una foto. La foto no se guarda en el teléfono.
- **Permisos**: `CAMERA` para tomar la foto; la galería no necesita permiso.

### Cómo responde a los problemas

| Situación | Qué ve el usuario | ¿Se dice en voz alta? |
|---|---|---|
| Silencio o no se entendió | "No te entendí bien. ¿Me lo repites?" | Sí |
| Permiso de micrófono denegado | Cómo concederlo en los ajustes | No |
| Sin reconocedor o sin español | Que el teléfono no tiene reconocimiento disponible | No |
| Error del servicio (red, ocupado…) | "No pude escucharte…" | No |
| Tocar el orbe mientras escucha o habla | Se cancela el turno | — |

El interruptor **Voz** de la pantalla desactiva las respuestas habladas (útil en lugares silenciosos).

## 7. Plan de sincronización con Supabase

> Aún no implementado. El esquema local ya está preparado para esto.

### Principios

- **Offline-first**: la UI siempre lee y escribe SQLite. La red nunca bloquea una pantalla.
- **Un usuario, varios dispositivos**: conflictos poco frecuentes; basta con *last-write-wins* por fila.
- **El servidor no confía en el reloj del cliente para descargar**: usa su propia marca de tiempo.

### Esquema en Supabase (Postgres)

Mismas tablas y columnas, con tipos nativos y tres agregados:

```sql
create table public.tasks (
  id                uuid primary key,
  user_id           uuid not null default auth.uid() references auth.users on delete cascade,
  list_id           uuid null,
  title             text not null,
  normalized_title  text not null,
  notes             text null,
  due_at            timestamptz null,
  status            smallint not null default 0,
  completed_at      timestamptz null,
  source            smallint not null default 0,
  created_at        timestamptz not null,
  updated_at        timestamptz not null,   -- reloj del cliente: resuelve conflictos
  deleted_at        timestamptz null,
  server_updated_at timestamptz not null default now()  -- reloj del servidor: marca de agua de descarga
);

-- Trigger: server_updated_at = now() en cada INSERT/UPDATE.
-- RLS: cada usuario solo ve y modifica sus filas.
alter table public.tasks enable row level security;
create policy "dueño" on public.tasks
  using (user_id = auth.uid()) with check (user_id = auth.uid());
```

`list_id` y `task_id` no llevan FK estricta (o la llevan `deferrable`), para tolerar que un evento
llegue antes que su tarea durante una sincronización parcial.

### Subida (push)

Para cada tabla, en orden `task_lists → tasks → completion_events → memory_notes`:

1. Leer filas con `is_dirty = 1` en lotes (p. ej. 200).
2. `upsert` en Supabase con resolución last-write-wins: solo se sobrescribe si
   `excluded.updated_at > tabla.updated_at` (función RPC o `on conflict … do update … where`).
3. Marcar como limpias **solo si no cambiaron mientras se subían**:
   `UPDATE tasks SET is_dirty = 0 WHERE id = ? AND updated_at = ?`.
   Si el usuario editó la fila entretanto, sigue sucia y sube en la próxima vuelta.

Usar `is_dirty` (y no "`updated_at` > última subida") evita perder cambios hechos con el reloj del
teléfono atrasado o registros con fecha retroactiva.

### Descarga (pull)

1. Pedir filas con `server_updated_at > sync_state.last_pulled_at` (incluye borrados lógicos).
2. Aplicar cada fila remota si **no existe localmente**, o si `remota.updated_at > local.updated_at`
   y la local no está sucia (si está sucia y es más nueva, gana la local y se subirá).
3. Guardar el mayor `server_updated_at` recibido en `sync_state`.

### Conflictos

| Caso | Resolución |
|---|---|
| Misma tarea editada en dos dispositivos | Last-write-wins por `updated_at` (fila completa). |
| Tarea borrada en uno y editada en otro | Gana la operación más reciente; el borrado es una edición más (`deleted_at`). |
| Historial (`completion_events`) | Append-only con UUID únicos: no hay conflictos, se unen. |

### Cuándo sincronizar

Al abrir la app, al volver a primer plano, tras cada escritura (con *debounce* de unos segundos) y
periódicamente con conexión. Más adelante, Supabase Realtime puede disparar un pull inmediato.

### Credenciales

Ninguna clave va en el repositorio. La URL y la *anon key* de Supabase (públicas por diseño, la
protección real es RLS) se inyectarán en compilación desde secretos de CI o configuración local
ignorada por git. La sesión del usuario se guarda en `SecureStorage`. La clave de Gemini ya vive
ahí (§5); con un backend propio podrá pasar a una función del servidor para no estar en el teléfono.

### Limpieza

Los borrados lógicos con más de 90 días podrán purgarse en el servidor cuando todos los
dispositivos hayan sincronizado después de esa fecha.

## 8. Decisiones de diseño

| Decisión | Por qué |
|---|---|
| UUID v7 generados en el cliente | Crear sin conexión; orden temporal para índices; sin colisiones entre dispositivos. |
| Fechas en milisegundos Unix UTC | Ordenables, compactas y sin ambigüedad de zona horaria. La presentación convierte a hora local. |
| SQL explícito en migraciones (no `CreateTable<T>`) | El esquema es legible, revisable y se traslada 1:1 a Postgres. |
| Records de persistencia separados de las entidades | El dominio no lleva atributos de SQLite; las entidades protegen sus invariantes con setters privados y se reconstruyen con `Rehydrate`. |
| `TimeProvider` inyectado | Pruebas deterministas de "hoy", "ayer" y zonas horarias. |
| Historial append-only con copia del título | Responde "¿cuándo?" aunque la tarea cambie o desaparezca, y sincroniza sin conflictos. |
| Gemini como **intérprete** (`IUtteranceInterpreter`), no como asistente | El modelo solo traduce la frase a JSON; qué se guarda y cómo se responde sigue en Core, con pruebas y con las mismas reglas con o sin IA. |
| Respaldo por reglas | Sin clave, sin red o sin cuota, Nido sigue entendiendo lo básico. |
| Confirmar antes de guardar | La voz y el modelo se equivocan; nada se escribe sin que el usuario lo vea ("Entendí 3 tareas"). |
| Clave por defecto desde un secreto de CI, reemplazable en Ajustes (`SecureStorage`) | Funciona al instalar sin pegar nada y ningún secreto vive en el repo; quien quiera usa su propia clave. |
| `OrbRenderer` sin dependencias de MAUI | El dibujo se puede probar y capturar fuera de la app. |
| Flujo de voz en Core, reconocimiento y síntesis como puertos | La lógica del turno se prueba sin dispositivo; la plataforma solo aporta E/S. |
| `SpeechRecognizer` nativo en vez de un paquete | Resultados parciales y nivel de voz real para el orbe, sin dependencias extra. |
| Central Package Management | Versiones de NuGet en un solo lugar (`Directory.Packages.props`). |

## 9. Hoja de ruta

| Fase | Alcance |
|---|---|
| **0** ✅ | Arquitectura, modelo de datos, pantallas con datos de demo, orbe, CI. |
| **1** ✅ | Voz real: reconocimiento (Android SpeechRecognizer) y síntesis (TTS); permiso de micrófono. Gemini interpreta lo que dices (JSON estructurado) con respaldo por reglas; confirmación "Entendí N tareas"; registrar lo hecho ("ya compré aceite"); Ajustes para reemplazar la clave (por defecto desde el secreto de CI) con `SecureStorage`. |
| **2** ✅ | Tareas que se repiten (al marcar una se crea la siguiente) y resumen de la mañana a la hora elegida. Los avisos a la hora de cada tarea ya llegaron con la fase 1. |
| **3** (esta) | Semana con el calendario del teléfono y choques de horario; pantallas para tablet; `Nido.Api` como intermediario de Gemini. |
| 4 | Sincronización con Supabase, autenticación y RLS; aviso al salir del trabajo; widgets. |
