# Nido 🪺

[![CI](https://github.com/mparicahua/Nido-app-v1/actions/workflows/ci.yml/badge.svg)](https://github.com/mparicahua/Nido-app-v1/actions/workflows/ci.yml)

App personal de **tareas y memoria por voz** para Android, hecha con .NET MAUI (.NET 10).
Nido recuerda lo que haces para poder responder preguntas como *"¿ya compré aceite?"* o
*"¿dónde dejé las llaves de repuesto?"*.

![Estados del orbe de voz](docs/img/orbe-estados.png)

## Estado: fase 1 (voz real + Gemini)

- Solución con Clean Architecture: `Core` (dominio y casos de uso), `Infrastructure` (SQLite),
  `App` (MAUI + MVVM) y `Tests` (xUnit).
- Modelo de datos listo para sincronizar con Supabase: UUID v7, auditoría de fechas, borrado
  lógico, outbox local e historial de tareas hechas.
- Pantallas **Hoy**, **Hablar con Nido**, **Listas** y **Asistente** con datos de ejemplo, barra
  inferior y orbe animado con SkiaSharp.
- CI con GitHub Actions: pruebas + compilación del APK en cada push y pull request.
- **Voz real**: reconocimiento nativo de Android con texto parcial y orbe animado por el nivel de
  tu voz; Nido responde en voz alta en español.
- **Gemini** interpreta lo que dices (JSON estructurado: intención, tareas, consulta) y Nido
  muestra "Entendí N tareas" para confirmar antes de guardar. "Ya compré aceite" registra lo hecho
  hoy. Sin clave, Nido sigue funcionando con reglas locales.
- **Ajustes**: pegas tu clave de Gemini una vez y se guarda cifrada en el teléfono
  (`SecureStorage`). No hay claves en el repo, el CI ni el APK.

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

1. Crea una clave de API gratuita en [Google AI Studio](https://aistudio.google.com/apikey).
2. En la app, toca el engranaje de **Hablar** o **Asistente** y pégala en **Ajustes**.

La clave queda cifrada en el teléfono. Sin ella, Nido entiende las frases frecuentes con reglas
locales.
