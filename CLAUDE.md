# CLAUDE.md

Guía para trabajar en **Nido**: app personal de tareas y memoria por voz en .NET MAUI (.NET 10, C#),
solo Android por ahora. Proyecto de portafolio: la calidad del código y de la arquitectura importa
tanto como la funcionalidad.

La arquitectura completa, el modelo de datos y el plan de sincronización están en
[`docs/arquitectura.md`](docs/arquitectura.md). Léelo antes de cambiar el esquema o agregar capas.

## Comandos

```bash
# Pruebas (no necesitan el workload de MAUI)
dotnet test tests/Nido.Tests

# Compilar solo las capas puras
dotnet build src/Nido.Infrastructure

# App Android (requiere: dotnet workload install maui-android, JDK 17+ y Android SDK)
dotnet build src/Nido.App -f net10.0-android
dotnet build src/Nido.App -f net10.0-android -t:Run   # instala y abre en el emulador/dispositivo
```

`Nido.slnx` incluye la app: `dotnet build Nido.slnx` falla si no está instalado el workload de MAUI.
Para validar sin Android, usa el proyecto de pruebas.

## Estructura y reglas de dependencia

```
src/Nido.Core            Dominio: entidades, casos de uso, puertos (interfaces). Sin paquetes NuGet.
src/Nido.Infrastructure  SQLite (sqlite-net-pcl) detrás de los puertos de Core. Migraciones y seeder.
                         Assistant/: intérprete con Gemini (REST + JSON estructurado, sin SDK).
src/Nido.App             MAUI: Views (XAML), ViewModels (CommunityToolkit.Mvvm), Controls (orbe SkiaSharp),
                         voz (Platforms/Android/Voice: SpeechRecognizer nativo; Services/Voice: TTS).
tests/Nido.Tests         xUnit: dominio, casos de uso (dobles en memoria) e integración con SQLite real.
```

- **Core no depende de nada** (ni MAUI, ni SQLite, ni paquetes). Si necesitas algo externo, define
  una interfaz en `Nido.Core/Abstractions` e impleméntala en Infrastructure.
- **Infrastructure** solo conoce Core. Sus clases concretas son `internal`; se exponen vía
  `DependencyInjection.AddNidoInfrastructure`.
- **App** usa casos de uso; los ViewModels no tocan repositorios ni SQL. App referencia
  Infrastructure únicamente para registrar dependencias en `MauiProgram`.
- Toda dependencia nueva se registra en `MauiProgram.cs` (casos de uso y ViewModels: transient;
  base de datos y repositorios: singleton).

## Convenciones

**Idioma**: identificadores y nombres de archivos en **inglés**; textos de UI, comentarios XML,
documentación, mensajes de excepción y nombres de pruebas descriptivos en **español**.

**C#**
- Namespaces con ámbito de archivo, `Nullable` y `ImplicitUsings` activados.
- Constructores primarios para inyectar dependencias en casos de uso, repositorios y ViewModels.
- Campos privados `_camelCase`. Clases `sealed` salvo que se diseñen para herencia.
- Todos los proyectos, incluida la app, compilan con **advertencias como errores**
  (`Directory.Build.props`). No suprimas analizadores sin justificarlo en `.editorconfig`.
- Versiones de NuGet **solo** en `Directory.Packages.props` (Central Package Management);
  en los `.csproj` va `<PackageReference Include="..." />` sin versión.

**Dominio**
- Toda entidad hereda de `Entity`: `Id` (UUID v7 vía `IdGenerator.NewId(timeProvider)`),
  `CreatedAt`, `UpdatedAt`, `DeletedAt`.
- Las mutaciones pasan por métodos de la entidad que llaman a `Touch(now)`. Nada de setters públicos.
- Nunca borres filas: usa `SoftDelete(now)`. Las consultas filtran `deleted_at IS NULL`.
- El tiempo siempre viene de `TimeProvider` inyectado; nunca `DateTime.Now`/`DateTimeOffset.UtcNow`
  en Core ni Infrastructure.
- Completar o reabrir una tarea genera un `CompletionEvent` y se guarda con
  `ITaskRepository.UpdateWithEventAsync` (transacción única).
- Errores de reglas de negocio: `DomainException`; entidad inexistente: `NotFoundException`.

**Persistencia**
- Tablas y columnas en `snake_case`; fechas como milisegundos Unix UTC (`INTEGER`).
- Las entidades no llevan atributos de SQLite: se mapean desde/hacia `Persistence/Records/*Record`
  con `RecordMapper`. Las entidades se reconstruyen con su método estático `Rehydrate`.
- Cada escritura marca `is_dirty = 1` (outbox para la futura sincronización con Supabase).
- **Cambiar el esquema = nueva migración** (`Migrations/V2….cs` añadida al final de
  `SchemaMigrator.Migrations`). Nunca edites una migración ya publicada. Actualiza la tabla
  correspondiente en `docs/arquitectura.md`.
- Consultas con SQL explícito y parámetros (`?`), nunca interpolando valores. Para `LIKE` usa
  `RecordMapper.ToLikeContains`.

**MVVM / XAML**
- `[ObservableProperty]` sobre propiedades parciales (`public partial string X { get; set; }`) y
  `[RelayCommand]` para comandos.
- Todas las páginas y plantillas declaran `x:DataType` (bindings compilados). Para comandos del
  ViewModel de la página dentro de una plantilla: `Source={RelativeSource AncestorType={x:Type vm:…}}, x:DataType=vm:…`.
- Diseño en `docs/diseno/` (HTML y capturas). Temas claro y oscuro: los colores que cambian con el
  tema viven en `Resources/Styles/LightTheme.xaml` y `DarkTheme.xaml` y se usan **siempre** con
  `DynamicResource`; los fijos (naranja, orbe, pantalla de voz) en `Colors.xaml` con `StaticResource`.
  `ThemeService` aplica la preferencia de Perfil (Claro, Oscuro o Auto). Nunca escribas colores
  sueltos en las vistas; los colores de las listas salen de `CategoryPalette` (cinco familias).
- Letras: `Hanken`/`HankenMedium`/`HankenSemiBold`/`HankenBold` para el texto y `Serif`/`SerifItalic`
  (Instrument Serif) para titulares. Licencias en `docs/licencias/fuentes-OFL.txt`.
- Iconos: trazos `Path` con el estilo `StrokeIcon` (datos de 24 × 24 del diseño), no imágenes.
- La barra inferior es `Controls/BottomNav` (la de Shell va oculta): cada pantalla principal la
  pone al final de su `Grid` con `Current="today|lists|profile"`.
- Las páginas reciben su ViewModel por constructor y cargan datos en `OnAppearing`.
- Los ViewModels esperan `AppInitializer.EnsureInitializedAsync()` antes de leer datos.

**Voz**
- El flujo de un turno vive en `VoiceTurnUseCase` (Core). La plataforma solo implementa
  `ISpeechInput` / `ISpeechOutput`; no metas lógica de conversación en el ViewModel ni en Android.
- El código de Android va en `Platforms/Android` (solo compila para Android). Si usas una API más
  nueva que la mínima (API 24), protégela con `OperatingSystem.IsAndroidVersionAtLeast(n)`: CA1416
  es error.
- `SpeechRecognizer` solo se usa en el hilo principal (`MainThread.InvokeOnMainThreadAsync`).

**Asistente**
- `NidoAssistant` (Core) entiende con `IUtteranceInterpreter` (Gemini) y, si devuelve otro estado
  que `Interpreted`, con `RuleBasedInterpreter`. El intérprete nunca lanza por fallos del servicio.
- Gemini solo traduce la frase a `UtteranceInterpretation`: la lógica (qué guardar, qué responder)
  vive en Core. Una intención nueva = valor en `AssistantIntent` + esquema en `GeminiProtocol` +
  regla local + pruebas.
- Tareas nuevas, cosas hechas, cambios y borrados **no se guardan desde el asistente**: se devuelven como
  `TaskProposal`, se confirman en `ConfirmTasksPage` y se aplican con `ApplyTaskProposalUseCase`.
- `AssistantReply.Blocks` lleva lo que el chat muestra bajo el texto: `ChecklistBlock` (casillas
  que completan o reabren tareas) y `OptionsBlock` (respuestas que se tocan). La voz solo lee el texto,
  así que el texto debe bastar por sí solo.
- JSON con `JsonNode`/`JsonDocument` (nada de serialización por reflexión: el APK se recorta).
- **Un solo cerebro**: el chat y la voz usan el mismo `IAssistant`. La voz solo convierte voz↔texto
  (`VoiceTurnUseCase`). `ConversationMemory` (Core, singleton) guarda las últimas frases para que
  Gemini entienda referencias («bórrala», «la de ayer»); `ConversationService` (App, singleton)
  guarda los mensajes que muestran las dos pantallas. No crees otra lista de mensajes por pantalla.

**Pruebas**
- Nombre: `Metodo_Escenario` o una frase que describa el comportamiento.
- Casos de uso: con `InMemoryStore` (tests/Nido.Tests/Support). Repositorios: con
  `SqliteTestDatabase` (archivo temporal real y el mismo registro de DI que la app).
- Reloj: `TestClock.Create()` (zona UTC−5 fija, 13/12/2026 10:00 local).
- Gemini: `GeminiUtteranceInterpreter` con `StubHttpHandler` (nunca la API real ni una clave real);
  el asistente con `FakeInterpreter`.
- Toda regla de dominio o consulta nueva lleva su prueba.

## Lo que NO se hace (todavía)

- **Sin claves ni secretos en el código ni en el repo** (Supabase, Gemini, keystores). La clave de
  Gemini por defecto llega al compilar desde la variable `NIDO_GEMINI_API_KEY` (en CI, el secreto
  `GEMINI_API_KEY`) como `AssemblyMetadata`; la del usuario (Perfil, `SecureStorage`) tiene
  prioridad. Sin la variable, todo compila y funciona con reglas locales.
- Sin sincronización todavía: el plan está en `docs/arquitectura.md` §7; respeta `is_dirty`,
  `updated_at` y el borrado lógico para no romperlo.
- Permisos del manifiesto: `RECORD_AUDIO` (voz), `CAMERA` (foto en Capturar), `INTERNET` (solo para Gemini) y, para los avisos,
  `POST_NOTIFICATIONS`, `SCHEDULE_EXACT_ALARM` y `RECEIVE_BOOT_COMPLETED`. No agregues otros hasta
  que se usen.
- Avisos: `SyncRemindersUseCase` (Core) calcula qué avisar e `IReminderScheduler` los programa
  (`Platforms/Android/Reminders`: `AlarmManager` + notificación). `ReminderService` (App) los
  sincroniza al abrir y al salir de la app, y después de confirmar tareas. Si cambias tareas desde
  otro lugar, no hace falta sincronizar a mano: al salir de la app se reprograma todo.

## CI

`.github/workflows/ci.yml` corre en cada push y pull request:
1. **test**: compila y ejecuta `tests/Nido.Tests` (Release) y publica resultados y cobertura.
2. **android**: instala el workload `maui-android`, compila `Nido.App` en Release y publica el APK
   como artefacto.

Si `dotnet workload install maui-android` falla con un 500 de nuget.org (su endpoint de metadatos
`registration` falla con algunos packs de Android), instala desde una carpeta local como hace el CI:

```bash
python3 eng/download-workload-packs.py maui-android ./.packs linux-x64   # osx-arm64, win-x64…
dotnet workload install maui-android --skip-manifest-update --source ./.packs
```
