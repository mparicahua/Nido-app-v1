using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Nido.Core.Entities;
using Nido.Core.UseCases.Settings;

namespace Nido.App.ViewModels;

/// <summary>Ajustes: la clave de Gemini se pega una vez y se guarda cifrada en el teléfono.</summary>
public sealed partial class SettingsViewModel(
    ManageApiKeyUseCase manageApiKey,
    ILauncher launcher,
    ILogger<SettingsViewModel> logger) : ObservableObject
{
    /// <summary>Página de Google AI Studio donde se crea la clave.</summary>
    public static readonly Uri ApiKeyPage = new("https://aistudio.google.com/apikey");

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveKeyCommand))]
    public partial bool IsConfigured { get; set; }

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
        try
        {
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

    [RelayCommand(CanExecute = nameof(IsConfigured))]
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

    private void Show(ApiKeyStatus status)
    {
        IsConfigured = status.IsConfigured;
        StatusText = status.IsConfigured
            ? $"Gemini activo · clave {status.Hint}"
            : "Sin clave: Nido entiende frases con reglas locales.";
    }
}
