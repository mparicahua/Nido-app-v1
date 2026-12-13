# Arquitectura de Nido

Nido es una app personal de tareas y memoria por voz. Este documento describe cómo está construida
(fases 0 y 1), el modelo de datos local, la conversación por voz y el plan para sincronizar con
Supabase más adelante.

- [1. Capas](#1-capas)
- [2. Proyectos](#2-proyectos)
- [3. Modelo de datos](#3-modelo-de-datos)
- [4. El historial: "¿ya compré aceite?"](#4-el-historial-ya-compré-aceite)
- [5. Voz](#5-voz)
- [6. Plan de sincronización con Supabase](#6-plan-de-sincronización-con-supabase)
- [7. Decisiones de diseño](#7-decisiones-de-diseño)
- [8. Hoja de ruta](#8-hoja-de-ruta)

---

## 1. Capas

Clean Architecture con una regla simple: **las dependencias apuntan hacia el dominio**.

```mermaid
flowchart LR
    App["Nido.App<br/>MAUI · MVVM · SkiaSharp"] --> Core
    App --> Infra
    Infra["Nido.Infrastructure<br/>SQLite (sqlite-net-pcl)"] --> Core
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
  `ISpeechInput`, `ISpeechOutput`…
- **Infrastructure** define *cómo*: implementa los puertos con SQLite. Más adelante aquí vivirán
  el cliente de Supabase y el de Gemini.
- **App** es la presentación: páginas XAML, ViewModels (CommunityToolkit.Mvvm) y el orbe animado.
  También implementa los puertos que dependen del dispositivo: el reconocimiento de voz nativo de
  Android (`Platforms/Android/Voice`) y la síntesis de voz.
  Los ViewModels solo hablan con casos de uso, nunca con repositorios ni SQL.

El tiempo se inyecta como `TimeProvider` (BCL) en todos los casos de uso, por lo que las pruebas
controlan el reloj con `FakeTimeProvider` y no dependen de la hora real ni de la zona horaria de la
máquina.

## 2. Proyectos

```
src/
  Nido.Core/
    Entities/          Entity (base), TaskItem, TaskList, CompletionEvent, MemoryNote
    Abstractions/      Puertos: repositorios, IAssistant, ISpeechInput, ISpeechOutput
    UseCases/          Tasks/ Lists/ History/ Memories/ Assistant/ Voice/
    Common/            TextNormalizer, IdGenerator (UUID v7), RelativeTime, QuestionTermExtractor
  Nido.Infrastructure/
    Persistence/       NidoDatabase, RecordMapper
      Records/         Filas de SQLite (DTOs con atributos de sqlite-net)
      Repositories/    Implementaciones Sqlite*Repository
      Migrations/      SchemaMigrator + V1InitialSchema (SQL explícito)
    Seeding/           DemoDataSeeder (datos de la fase 0)
    DependencyInjection.cs
  Nido.App/
    Views/             TodayPage, TalkPage, ListsPage, ListDetailPage, AssistantPage, TaskRowView
    ViewModels/        Un ViewModel por pantalla + modelos de fila
    Controls/          OrbView (SKCanvasView) y OrbRenderer (dibujo puro con SkiaSharp)
    Services/          AppInitializer, IDialogService, INavigationService
      Voice/           MauiSpeechOutput (TTS), UnsupportedSpeechInput
    Platforms/Android/
      Voice/           AndroidSpeechInput + SpeechListener (SpeechRecognizer nativo)
tests/
  Nido.Tests/          Pruebas de dominio, casos de uso (dobles en memoria) e integración con SQLite real
```

### Pantallas

| Pantalla | Qué muestra | Datos |
|---|---|---|
| **Hoy** | Saludo, progreso del día y tareas agrupadas (atrasadas, para hoy, cuando puedas, hechas hoy) | SQLite (datos de demo) |
| **Hablar** | Orbe animado con 4 estados, texto parcial mientras hablas, transcripción, sugerencias y opción de respuesta hablada | **Voz real** (fase 1): reconocimiento nativo de Android y síntesis de voz; respuesta del `IAssistant` local |
| **Listas** | Tarjetas por lista con avance; detalle con alta de elementos | SQLite |
| **Asistente** | Chat escrito con Nido | `RuleBasedAssistant` (sin IA) |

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
| `list_id` | TEXT NULL | Lista a la que pertenece (sin FK en SQLite, ver §6). |
| `title` | TEXT | Texto visible (máx. 200). |
| `normalized_title` | TEXT | Minúsculas, sin tildes (conserva la ñ), espacios colapsados. Para búsquedas. |
| `notes` | TEXT NULL | Notas libres. |
| `due_at` | INTEGER NULL | Fecha límite. |
| `status` | INTEGER | `0` pendiente · `1` hecha. |
| `completed_at` | INTEGER NULL | Última vez que se marcó como hecha (estado actual). |
| `source` | INTEGER | `0` manual · `1` voz · `2` asistente. |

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
    participant A as IAssistant (RuleBasedAssistant)
    participant UC as AskLastCompletionUseCase
    participant R as ICompletionHistoryRepository
    U->>VM: "¿Ya compré aceite?"
    VM->>A: ReplyAsync(texto)
    A->>UC: ExecuteAsync(texto)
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

`QuestionTermExtractor` es una heurística de la fase 0 (quita palabras vacías y verbos comunes).
Con Gemini, el modelo devolverá intención y término estructurados; la heurística queda como
respaldo sin conexión.

## 5. Voz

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
  eso la app no los "ve". La app sigue **sin permiso de Internet**: el reconocimiento lo hace el
  servicio de voz del sistema.
- **Lo que se crea por voz** se guarda con `source = Voice` (el asistente recibe el canal).

### Cómo responde a los problemas

| Situación | Qué ve el usuario | ¿Se dice en voz alta? |
|---|---|---|
| Silencio o no se entendió | "No te entendí bien. ¿Me lo repites?" | Sí |
| Permiso de micrófono denegado | Cómo concederlo en los ajustes | No |
| Sin reconocedor o sin español | Que el teléfono no tiene reconocimiento disponible | No |
| Error del servicio (red, ocupado…) | "No pude escucharte…" | No |
| Tocar el orbe mientras escucha o habla | Se cancela el turno | — |

El interruptor **Voz** de la pantalla desactiva las respuestas habladas (útil en lugares silenciosos).

## 6. Plan de sincronización con Supabase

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
ignorada por git. La sesión del usuario se guarda en `SecureStorage`. Lo mismo aplicará a la clave
de Gemini, que idealmente se usará a través de una función del servidor y no desde el teléfono.

### Limpieza

Los borrados lógicos con más de 90 días podrán purgarse en el servidor cuando todos los
dispositivos hayan sincronizado después de esa fecha.

## 7. Decisiones de diseño

| Decisión | Por qué |
|---|---|
| UUID v7 generados en el cliente | Crear sin conexión; orden temporal para índices; sin colisiones entre dispositivos. |
| Fechas en milisegundos Unix UTC | Ordenables, compactas y sin ambigüedad de zona horaria. La presentación convierte a hora local. |
| SQL explícito en migraciones (no `CreateTable<T>`) | El esquema es legible, revisable y se traslada 1:1 a Postgres. |
| Records de persistencia separados de las entidades | El dominio no lleva atributos de SQLite; las entidades protegen sus invariantes con setters privados y se reconstruyen con `Rehydrate`. |
| `TimeProvider` inyectado | Pruebas deterministas de "hoy", "ayer" y zonas horarias. |
| Historial append-only con copia del título | Responde "¿cuándo?" aunque la tarea cambie o desaparezca, y sincroniza sin conflictos. |
| `IAssistant` en Core, implementación por reglas en la fase 0 | La UI ya conversa; Gemini será otra implementación del mismo puerto. |
| `OrbRenderer` sin dependencias de MAUI | El dibujo se puede probar y capturar fuera de la app. |
| Flujo de voz en Core, reconocimiento y síntesis como puertos | La lógica del turno se prueba sin dispositivo; la plataforma solo aporta E/S. |
| `SpeechRecognizer` nativo en vez de un paquete | Resultados parciales y nivel de voz real para el orbe, sin dependencias extra. |
| Central Package Management | Versiones de NuGet en un solo lugar (`Directory.Packages.props`). |

## 8. Hoja de ruta

| Fase | Alcance |
|---|---|
| **0** ✅ | Arquitectura, modelo de datos, pantallas con datos de demo, orbe, CI. |
| **1** (esta) | Voz real: reconocimiento (Android SpeechRecognizer) y síntesis (TTS); permiso de micrófono. |
| 2 | Gemini como `IAssistant`: intención estructurada, creación de tareas por voz. |
| 3 | Sincronización con Supabase (este plan), autenticación y RLS. |
| 4 | Recordatorios y notificaciones locales; widgets. |
