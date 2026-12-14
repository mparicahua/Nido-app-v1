# Nido 🪺

[![CI](https://github.com/mparicahua/Nido-app-v1/actions/workflows/ci.yml/badge.svg)](https://github.com/mparicahua/Nido-app-v1/actions/workflows/ci.yml)

App personal de **tareas y memoria por voz** para Android, hecha con .NET MAUI (.NET 10).
Nido recuerda lo que haces para poder responder preguntas como *"¿ya compré aceite?"* o
*"¿dónde dejé las llaves de repuesto?"*.

![Estados del orbe de voz](docs/img/orbe-estados.png)

## Estado: fase 3 (semana, tablet y servidor)

- Solución con Clean Architecture: `Core` (dominio y casos de uso), `Infrastructure` (SQLite),
  `App` (MAUI + MVVM) y `Tests` (xUnit).
- Modelo de datos listo para sincronizar con Supabase: UUID v7, auditoría de fechas, borrado
  lógico, outbox local e historial de tareas hechas.
- Pantallas **Hoy**, **Hablar con Nido**, **Listas**, **Nido (chat)** y **Perfil** con el diseño de
  `docs/diseno/`: temas claro y oscuro, Hanken Grotesk e Instrument Serif, barra inferior con el
  micrófono al centro y orbe animado con SkiaSharp.
- CI con GitHub Actions: pruebas + compilación del APK en cada push y pull request.
- **Voz real**: reconocimiento nativo de Android con texto parcial y orbe animado por el nivel de
  tu voz; Nido responde en voz alta en español.
- **Gemini** interpreta lo que dices (JSON estructurado: intención, tareas, consulta) y Nido
  muestra "Entendí N tareas" para confirmar antes de guardar. "Ya compré aceite" registra lo hecho
  hoy. Sin clave, Nido sigue funcionando con reglas locales.
- **Perfil**: la app puede traer una clave de Gemini incluida al compilar (secreto de CI) y puedes
  reemplazarla pegando la tuya, que se guarda cifrada en el teléfono (`SecureStorage`). No hay
  claves en el repo.
- **Fase 2**: tareas que se repiten (al marcar una, aparece la siguiente) y un resumen de la mañana
  a la hora que elijas. **Capturar** convierte el texto o la foto de una nota en tareas.
- **Semana**: tocando un día de la tira de Hoy ves la semana con los eventos del calendario del
  teléfono (solo lectura). Si una tarea choca con un evento, Nido propone un hueco libre.

Aún sin sincronización: ver la [hoja de ruta](docs/arquitectura.md#9-hoja-de-ruta).

## Arquitectura

```
Nido.App  ──►  Nido.Core  ◄──  Nido.Infrastructure
 (MAUI)        (dominio)        (SQLite, Gemini)
```

Detalles, tablas y plan de sincronización: **[docs/arquitectura.md](docs/arquitectura.md)**.
Convenciones de código: **[CLAUDE.md](CLAUDE.md)**.

## Cómo ejecutarlo

Requisitos: .NET SDK 10, workload `maui-android`, JDK 17+ y Android SDK (o Visual Studio /
Rider con soporte MAUI).

```bash
dotnet workload install maui-android
dotnet test tests/Nido.Tests                          # pruebas
dotnet build src/Nido.App -f net10.0-android -t:Run   # app en emulador o dispositivo
```

También puedes descargar el APK generado por CI desde la pestaña **Actions** (artefacto
`nido-android-apk`).

### Activar Gemini (opcional)

- **En el APK del CI:** crea el secreto de repositorio `GEMINI_API_KEY` (Settings → Secrets and
  variables → Actions). El CI lo incrusta como clave por defecto. Sin el secreto, compila igual.
- **En local:** `export NIDO_GEMINI_API_KEY=…` antes de compilar.
- **En la app:** abre **Perfil** en la barra inferior y pega tu clave en **Voz y asistente**
  (se crea en [Google AI Studio](https://aistudio.google.com/apikey)). Queda cifrada en el
  teléfono y tiene prioridad sobre la de compilación.

Sin ninguna clave, Nido entiende las frases frecuentes con reglas locales. Una clave incrustada en
el APK se puede extraer: restríngela a la API de Gemini en Google Cloud y no publiques el APK.
