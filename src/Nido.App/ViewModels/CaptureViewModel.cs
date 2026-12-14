using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Nido.App.Services;
using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Core.UseCases.Assistant;
using Nido.Core.UseCases.Capture;
using Nido.Core.UseCases.Lists;

namespace Nido.App.ViewModels;

/// <summary>Cómo se captura: escribiendo o pegando un texto, o con la foto de una nota.</summary>
public enum CaptureMode
{
    Text = 0,
    Photo = 1,
}

/// <summary>Una tarea encontrada: se puede desmarcar y corregir su título.</summary>
public sealed partial class CapturedTaskViewModel : ObservableObject
{
    public CapturedTaskViewModel(ProposedTask proposed, CategoryColors? colors, DateTimeOffset now)
    {
        Proposed = proposed;
        Title = proposed.Title;
        ListName = proposed.ListName ?? string.Empty;
        ListBackground = colors?.Pastel ?? Colors.Transparent;
        ListText = colors?.Deep ?? CategoryPalette.Neutral;
        When = string.Join(" · ", new[]
        {
            proposed.DueAt is { } due ? Formatting.DayAndTime(due, now) : string.Empty,
            proposed.Repeat is { } repeat ? Formatting.Repeat(repeat, proposed.DueAt) : string.Empty,
        }.Where(p => p.Length > 0));
    }

    public ProposedTask Proposed { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; } = true;

    [ObservableProperty]
    public partial string Title { get; set; }

    public string ListName { get; }

    public bool HasList => ListName.Length > 0;

    public Color ListBackground { get; }

    public Color ListText { get; }

    /// <summary>"Vie 25 sep · 10:00"; vacío si la nota no decía cuándo.</summary>
    public string When { get; }

    public bool HasWhen => When.Length > 0;

    public bool HasNoWhen => !HasWhen;

    public bool IsValid => !string.IsNullOrWhiteSpace(Title) && Title.Trim().Length <= TaskItem.MaxTitleLength;

    public ProposedTask ToConfirmed() => Proposed with { Title = Title.Trim() };

    [RelayCommand]
    private void ToggleSelected() => IsSelected = !IsSelected;
}

/// <summary>
/// Pantalla Capturar: Nido lee tareas de un texto o de la foto de una nota, el usuario las revisa
/// ("Encontré 3 tareas") y las agenda. No se guarda nada hasta tocar "Agendar".
/// </summary>
public sealed partial class CaptureViewModel(
    AppInitializer initializer,
    CaptureTasksUseCase capture,
    GetListsOverviewUseCase getLists,
    ApplyTaskProposalUseCase applyProposal,
    ReminderService reminders,
    INavigationService navigation,
    TimeProvider timeProvider,
    ILogger<CaptureViewModel> logger) : ObservableObject
{
    private const string StartMessage = "Toma una foto de tu nota o elige una de la galería.";

    private EntitySource _source = EntitySource.Photo;

    public ObservableCollection<CapturedTaskViewModel> Items { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTextMode), nameof(IsPhotoMode))]
    public partial CaptureMode Mode { get; set; } = CaptureMode.Photo;

    public bool IsTextMode => Mode == CaptureMode.Text;

    public bool IsPhotoMode => Mode == CaptureMode.Photo;

    /// <summary>Lo que el usuario escribe o pega en "Texto".</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadTextCommand))]
    public partial string Draft { get; set; } = string.Empty;

    /// <summary>La foto elegida, para mostrarla mientras se lee.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPhoto), nameof(HasNoPhoto))]
    public partial ImageSource? Photo { get; set; }

    public bool HasPhoto => Photo is not null;

    public bool HasNoPhoto => Photo is null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(ReadTextCommand), nameof(TakePhotoCommand), nameof(PickPhotoCommand), nameof(ScheduleCommand))]
    public partial bool IsReading { get; set; }

    public bool IsIdle => !IsReading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string Message { get; set; } = StartMessage;

    public bool HasMessage => Message.Length > 0;

    /// <summary>Número del encabezado "Encontré 3 tareas" (va en cursiva y color).</summary>
    [ObservableProperty]
    public partial string FoundCount { get; set; } = string.Empty;

    public bool HasItems => Items.Count > 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScheduleCommand))]
    public partial string ScheduleText { get; set; } = "Agendar";

    [RelayCommand]
    private void ShowText()
    {
        Mode = CaptureMode.Text;
        if (!HasItems)
        {
            Message = "Escribe o pega tus pendientes, uno por línea, y Nido los ordena.";
        }
    }

    [RelayCommand]
    private void ShowPhoto()
    {
        Mode = CaptureMode.Photo;
        if (!HasItems)
        {
            Message = StartMessage;
        }
    }

    /// <summary>"Voz" abre la pantalla de hablar con Nido.</summary>
    [RelayCommand]
    private Task ShowVoiceAsync() => NavigateAsync(AppRoutes.Talk);

    [RelayCommand]
    private Task CloseAsync() => NavigateAsync(AppShell.LastTab);

    private bool CanRead() => !IsReading;

    private bool CanReadText() => !IsReading && !string.IsNullOrWhiteSpace(Draft);

    [RelayCommand(CanExecute = nameof(CanReadText))]
    private Task ReadTextAsync() => RunAsync(
        EntitySource.Manual,
        "Leyendo tu texto…",
        () => capture.FromTextAsync(Draft));

    [RelayCommand(CanExecute = nameof(CanRead))]
    private Task TakePhotoAsync() => ReadPhotoAsync(async () =>
    {
        if (!MediaPicker.Default.IsCaptureSupported)
        {
            Message = "Este teléfono no tiene cámara disponible. Elige una foto de la galería.";
            return null;
        }

        return await MediaPicker.Default.CapturePhotoAsync(PhotoOptions(1));
    });

    [RelayCommand(CanExecute = nameof(CanRead))]
    private Task PickPhotoAsync() => ReadPhotoAsync(async () =>
        (await MediaPicker.Default.PickPhotosAsync(PhotoOptions(1)))?.FirstOrDefault());

    private bool CanSchedule() => !IsReading && Items.Any(i => i.IsSelected) && Items.Where(i => i.IsSelected).All(i => i.IsValid);

    [RelayCommand(CanExecute = nameof(CanSchedule))]
    private async Task ScheduleAsync()
    {
        IsReading = true;
        try
        {
            var confirmed = Items.Where(i => i.IsSelected).Select(i => i.ToConfirmed()).ToList();
            var result = await applyProposal.ExecuteAsync(confirmed, _source);
            ClearItems();
            Draft = string.Empty;
            Photo = null;
            Message = result.Summary;

            // Una tarea con hora recién guardada ya tiene su aviso.
            await reminders.SyncAsync(askPermission: true);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudieron agendar las tareas capturadas.");
            Message = "No pude guardar. Inténtalo de nuevo.";
        }
        finally
        {
            IsReading = false;
        }
    }

    /// <summary>Una foto pequeña basta para leer la letra y sube rápido.</summary>
    private static MediaPickerOptions PhotoOptions(int limit) => new()
    {
        Title = "Foto de tu nota",
        SelectionLimit = limit,
        MaximumWidth = 1600,
        MaximumHeight = 1600,
        CompressionQuality = 80,
    };

    private async Task ReadPhotoAsync(Func<Task<FileResult?>> choose)
    {
        FileResult? file;
        try
        {
            file = await choose();
        }
        catch (PermissionException)
        {
            Message = "Nido necesita permiso para usar la cámara. Puedes darlo en los ajustes del teléfono.";
            return;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo obtener la foto.");
            Message = "No pude abrir la cámara ni la galería.";
            return;
        }

        if (file is null)
        {
            return;
        }

        byte[] bytes;
        try
        {
            await using var stream = await file.OpenReadAsync();
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            bytes = memory.ToArray();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo leer la foto.");
            Message = "No pude abrir esa foto.";
            return;
        }

        if (bytes.Length > NoteImage.MaxBytes)
        {
            Message = "Esa foto es muy grande. Prueba con otra o tómala de nuevo.";
            return;
        }

        Photo = ImageSource.FromStream(() => new MemoryStream(bytes));
        var mime = ImageMimeType(file);
        await RunAsync(
            EntitySource.Photo,
            "Leyendo tu nota…",
            () => capture.FromPhotoAsync(new NoteImage(bytes, mime)));
    }

    /// <summary>
    /// Tipo de la imagen para Gemini, que acepta JPEG, PNG, WEBP y HEIC/HEIF. Android a veces informa
    /// "image/jpg" o nada; la foto reducida por la app es JPEG.
    /// </summary>
    private static string ImageMimeType(FileResult file)
    {
        string[] accepted = ["image/jpeg", "image/png", "image/webp", "image/heic", "image/heif"];
        var type = (file.ContentType ?? string.Empty).Trim();
        if (accepted.FirstOrDefault(a => string.Equals(a, type, StringComparison.OrdinalIgnoreCase)) is { } known)
        {
            return known;
        }

        var extension = Path.GetExtension(file.FileName ?? string.Empty).TrimStart('.');
        return accepted.FirstOrDefault(a => a.EndsWith("/" + extension, StringComparison.OrdinalIgnoreCase) && extension.Length > 0)
            ?? "image/jpeg";
    }

    private async Task RunAsync(EntitySource source, string readingMessage, Func<Task<CaptureResult>> read)
    {
        IsReading = true;
        ClearItems();
        Message = readingMessage;
        try
        {
            await initializer.EnsureInitializedAsync();
            var result = await read();
            _source = source;
            Message = result.Status switch
            {
                CaptureStatus.Found => result.Detail is { } textDetail
                    ? $"Las leí sin Gemini, así que revisa fechas y horas. Detalle: {textDetail}"
                    : string.Empty,
                CaptureStatus.NothingFound => "No encontré tareas ahí. Prueba con otra foto o escríbelas en Texto.",
                CaptureStatus.NeedsLanguageModel => "Para leer fotos, Nido usa Gemini. Pega tu clave en Perfil (toca tu inicial en Hoy).",
                CaptureStatus.InvalidKey => "Tu clave de Gemini no funcionó. Revísala en Perfil.",
                _ => result.Detail is { } detail
                    ? $"No pude leer la foto con Gemini. Detalle: {detail}"
                    : "No pude conectarme con Gemini. Revisa tu conexión e inténtalo de nuevo.",
            };

            if (result.Status == CaptureStatus.Found)
            {
                await ShowItemsAsync(result.Items);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Falló la captura.");
            Message = "Algo falló al leer. Inténtalo de nuevo.";
        }
        finally
        {
            IsReading = false;
        }
    }

    private async Task ShowItemsAsync(IReadOnlyList<ProposedTask> found)
    {
        var colors = new Dictionary<Guid, CategoryColors>();
        try
        {
            foreach (var summary in await getLists.ExecuteAsync())
            {
                colors[summary.List.Id] = CategoryPalette.For(summary.List.ColorHex);
            }
        }
        catch (Exception ex)
        {
            // Sin colores la lista igual se muestra.
            logger.LogWarning(ex, "No se pudieron leer los colores de las listas.");
        }

        var now = timeProvider.GetUtcNow();
        foreach (var proposed in found)
        {
            var item = new CapturedTaskViewModel(
                proposed,
                proposed.ListId is { } id && colors.TryGetValue(id, out var c) ? c : null,
                now);
            item.PropertyChanged += OnItemChanged;
            Items.Add(item);
        }

        FoundCount = found.Count == 1 ? "1 tarea" : $"{found.Count} tareas";
        OnPropertyChanged(nameof(HasItems));
        UpdateScheduleText();
    }

    private void ClearItems()
    {
        foreach (var item in Items)
        {
            item.PropertyChanged -= OnItemChanged;
        }

        Items.Clear();
        OnPropertyChanged(nameof(HasItems));
        UpdateScheduleText();
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CapturedTaskViewModel.IsSelected) or nameof(CapturedTaskViewModel.Title))
        {
            UpdateScheduleText();
        }
    }

    private void UpdateScheduleText()
    {
        var selected = Items.Count(i => i.IsSelected);
        ScheduleText = selected == 1 ? "Agendar 1 tarea" : $"Agendar {selected} tareas";
        ScheduleCommand.NotifyCanExecuteChanged();
    }

    private async Task NavigateAsync(string route)
    {
        try
        {
            await navigation.GoToTabAsync(route);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo abrir {Route} desde Capturar.", route);
        }
    }
}
