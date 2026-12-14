using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Nido.App.Services;
using Nido.Core.Abstractions;
using Nido.Core.Entities;
using Nido.Core.UseCases.Settings;
using Nido.Core.UseCases.Tasks;

namespace Nido.App.ViewModels;

/// <summary>
/// Perfil: el día en números, el tema (claro, oscuro o el del sistema) y la clave de Gemini, que se
/// pega una vez y se guarda cifrada en el teléfono.
/// </summary>
public sealed partial class SettingsViewModel(
    AppInitializer initializer,
    ManageApiKeyUseCase manageApiKey,
    GetTodayUseCase getToday,
    ThemeService theme,
    ReminderService reminders,
    INavigationService navigation,
    ILauncher launcher,
    ILogger<SettingsViewModel> logger) : ObservableObject
{
    /// <summary>Página de Google AI Studio donde se crea la clave.</summary>
    public static readonly Uri ApiKeyPage = new("https://aistudio.google.com/apikey");

    /// <summary>Nombre del perfil. Configurable en una fase futura.</summary>
    public string UserName { get; } = "Mharco";

    public string AvatarInitial => UserName[..1];

    /// <summary>Vuelve a la pantalla desde donde se abrió Perfil (Hoy o Listas).</summary>
    [RelayCommand]
    private Task BackAsync() => navigation.GoToTabAsync(AppShell.LastTab);

    public ObservableCollection<ChoiceViewModel> ThemeOptions { get; } = [];

    private bool _loadingReminders;

    /// <summary>Avisos de recordatorio a la hora de cada tarea.</summary>
    [ObservableProperty]
    public partial bool RemindersEnabled { get; set; }

    [ObservableProperty]
    public partial bool MorningSummaryEnabled { get; set; }

    [ObservableProperty]
    public partial TimeSpan? MorningSummaryTime { get; set; } = ReminderService.DefaultMorningTime;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRemindersNote))]
    public partial string RemindersNote { get; set; } = string.Empty;

    public bool HasRemindersNote => RemindersNote.Length > 0;

    [ObservableProperty]
    public partial string DoneTodayText { get; set; } = "0";

    [ObservableProperty]
    public partial string PendingTodayText { get; set; } = "0";

    [ObservableProperty]
    public partial string AnytimeText { get; set; } = "0";

    [ObservableProperty]
    public partial bool IsConfigured { get; set; }

    /// <summary>Solo la clave del usuario se borra; la de compilación queda como respaldo.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveKeyCommand))]
    public partial bool HasUserKey { get; set; }

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveKeyCommand))]
    public partial string KeyDraft { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string ErrorText { get; set; } = string.Empty;

    public bool HasError => ErrorText.Length > 0;

    [RelayCommand]
    public async Task LoadAsync()
    {
        LoadThemeOptions();
        _loadingReminders = true;
        RemindersEnabled = reminders.IsEnabled;
        MorningSummaryEnabled = reminders.IsMorningSummaryEnabled;
        MorningSummaryTime = reminders.MorningSummaryTime;
        _loadingReminders = false;
        try
        {
            await initializer.EnsureInitializedAsync();
            var today = await getToday.ExecuteAsync();
            DoneTodayText = today.CompletedToday.Count.ToString(Formatting.Spanish);
            PendingTodayText = today.PendingCount.ToString(Formatting.Spanish);
            AnytimeText = today.Anytime.Count.ToString(Formatting.Spanish);

            Show(await manageApiKey.GetStatusAsync());
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo leer el estado de la clave.");
            ErrorText = "No pude leer los ajustes.";
        }
    }

    private bool CanSaveKey() => !string.IsNullOrWhiteSpace(KeyDraft);

    [RelayCommand(CanExecute = nameof(CanSaveKey))]
    private async Task SaveKeyAsync()
    {
        try
        {
            Show(await manageApiKey.SaveAsync(KeyDraft));
            KeyDraft = string.Empty;
            ErrorText = string.Empty;
        }
        catch (DomainException ex)
        {
            ErrorText = ex.Message;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "No se pudo guardar la clave.");
            ErrorText = "No pude guardar la clave en el almacenamiento seguro del teléfono.";
        }
    }

    [RelayCommand(CanExecute = nameof(HasUserKey))]
    private async Task RemoveKeyAsync()
    {
        Show(await manageApiKey.RemoveAsync());
        ErrorText = string.Empty;
    }

    [RelayCommand]
    private async Task OpenApiKeyPageAsync()
    {
        try
        {
            await launcher.OpenAsync(ApiKeyPage);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo abrir el navegador.");
            ErrorText = $"Abre {ApiKeyPage} en el navegador.";
        }
    }

    partial void OnRemindersEnabledChanged(bool value)
    {
        if (!_loadingReminders)
        {
            _ = ApplyRemindersAsync(value);
        }
    }

    partial void OnMorningSummaryEnabledChanged(bool value)
    {
        if (!_loadingReminders)
        {
            _ = ApplyMorningSummaryAsync(value);
        }
    }

    partial void OnMorningSummaryTimeChanged(TimeSpan? value)
    {
        if (!_loadingReminders && value is { } time)
        {
            reminders.MorningSummaryTime = time;
            reminders.ScheduleMorningSummary();
        }
    }

    private async Task ApplyMorningSummaryAsync(bool enabled)
    {
        reminders.IsMorningSummaryEnabled = enabled;
        reminders.ScheduleMorningSummary();
        RemindersNote = enabled && !await reminders.EnsurePermissionAsync(askAgain: true)
            ? "Android no deja mostrar notificaciones a Nido. Actívalas en los ajustes del teléfono."
            : string.Empty;
    }

    private async Task ApplyRemindersAsync(bool enabled)
    {
        reminders.IsEnabled = enabled;
        RemindersNote = enabled && !await reminders.EnsurePermissionAsync(askAgain: true)
            ? "Android no deja mostrar notificaciones a Nido. Actívalas en los ajustes del teléfono."
            : string.Empty;
        await reminders.SyncAsync();
    }

    private void LoadThemeOptions()
    {
        ThemeOptions.Clear();
        foreach (var (preference, text) in new[] { (ThemePreference.Light, "Claro"), (ThemePreference.Dark, "Oscuro"), (ThemePreference.Auto, "Auto") })
        {
            ThemeOptions.Add(new ChoiceViewModel(preference.ToString(), text, SelectThemeAsync) { IsSelected = theme.Preference == preference });
        }
    }

    private Task SelectThemeAsync(ChoiceViewModel choice)
    {
        if (Enum.TryParse<ThemePreference>(choice.Key, out var preference))
        {
            theme.SetPreference(preference);
            foreach (var option in ThemeOptions)
            {
                option.IsSelected = option == choice;
            }
        }

        return Task.CompletedTask;
    }

    private void Show(ApiKeyStatus status)
    {
        IsConfigured = status.IsConfigured;
        HasUserKey = status.IsUserKey;
        StatusText = status.Source switch
        {
            ApiKeySource.User => $"Gemini activo · tu clave {status.Hint}",
            ApiKeySource.BuildDefault => $"Gemini activo · clave incluida en la app {status.Hint}. Pega otra para reemplazarla.",
            _ => "Sin clave: Nido entiende frases con reglas locales.",
        };
    }
}
