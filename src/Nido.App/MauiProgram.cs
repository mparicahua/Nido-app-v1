using Microsoft.Extensions.Logging;
using Nido.App.Services;
using Nido.App.Services.Voice;
using Nido.App.ViewModels;
using Nido.App.Views;
using Nido.Core.Abstractions;
using Nido.Core.UseCases.Assistant;
using Nido.Core.UseCases.Capture;
using Nido.Core.UseCases.History;
using Nido.Core.UseCases.Lists;
using Nido.Core.UseCases.Memories;
using Nido.Core.UseCases.Reminders;
using Nido.Core.UseCases.Settings;
using Nido.Core.UseCases.Tasks;
using Nido.Core.UseCases.Voice;
using Nido.Core.UseCases.Week;
using Nido.Infrastructure;
using Nido.Infrastructure.Persistence;
using SkiaSharp.Views.Maui.Controls.Hosting;

namespace Nido.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseSkiaSharp()
            .ConfigureFonts(fonts =>
            {
                // Diseño de Nido: Hanken Grotesk para el texto e Instrument Serif para los titulares.
                fonts.AddFont("HankenGrotesk-Regular.ttf", "Hanken");
                fonts.AddFont("HankenGrotesk-Medium.ttf", "HankenMedium");
                fonts.AddFont("HankenGrotesk-SemiBold.ttf", "HankenSemiBold");
                fonts.AddFont("HankenGrotesk-Bold.ttf", "HankenBold");
                fonts.AddFont("InstrumentSerif-Regular.ttf", "Serif");
                fonts.AddFont("InstrumentSerif-Italic.ttf", "SerifItalic");
            });

#if DEBUG
        builder.Logging.AddDebug();
#endif

        var databasePath = Path.Combine(FileSystem.AppDataDirectory, NidoDatabaseOptions.DefaultFileName);

        builder.Services
            .AddSingleton(TimeProvider.System)
            .AddNidoInfrastructure(databasePath)
            .AddNidoUseCases()
            .AddNidoPresentation();

        return builder.Build();
    }

    /// <summary>Casos de uso de Nido.Core. Son transitorios y sin estado.</summary>
    private static IServiceCollection AddNidoUseCases(this IServiceCollection services)
    {
        services.AddTransient<CreateTaskUseCase>();
        services.AddTransient<CompleteTaskUseCase>();
        services.AddTransient<ReopenTaskUseCase>();
        services.AddTransient<DeleteTaskUseCase>();
        services.AddTransient<GetTodayUseCase>();
        services.AddTransient<GetWeekUseCase>();
        services.AddTransient<CreateListUseCase>();
        services.AddTransient<GetListsOverviewUseCase>();
        services.AddTransient<GetListDetailUseCase>();
        services.AddTransient<AskLastCompletionUseCase>();
        services.AddTransient<GetRecentActivityUseCase>();
        services.AddTransient<SaveMemoryUseCase>();
        services.AddTransient<SearchMemoriesUseCase>();

        services.AddTransient<VoiceTurnUseCase>();
        services.AddTransient<ApplyTaskProposalUseCase>();
        services.AddTransient<ManageApiKeyUseCase>();
        services.AddTransient<SyncRemindersUseCase>();
        services.AddTransient<MorningSummaryUseCase>();
        services.AddTransient<CaptureTasksUseCase>();
        services.AddTransient<GetWeekAgendaUseCase>();
        services.AddTransient<RescheduleTaskUseCase>();

        // Entiende con Gemini (IUtteranceInterpreter, en Infrastructure) o con reglas locales si no hay clave.
        services.AddSingleton<ConversationMemory>();
        services.AddTransient<IAssistant, NidoAssistant>();
        return services;
    }

    private static IServiceCollection AddNidoPresentation(this IServiceCollection services)
    {
        services.AddSingleton<AppInitializer>();
        services.AddSingleton(Preferences.Default);
        services.AddSingleton<ThemeService>();
        services.AddSingleton<IDialogService, ShellDialogService>();
        services.AddSingleton<INavigationService, ShellNavigationService>();
        services.AddSingleton<ConversationService>();
        services.AddTransient<ReminderService>();
        services.AddSingleton(Launcher.Default);

        // La clave de Gemini la pega el usuario en Ajustes y se guarda cifrada en el teléfono.
        services.AddSingleton(SecureStorage.Default);
        services.AddSingleton<IApiKeyStore, SecureApiKeyStore>();

        // Voz: reconocimiento nativo en Android; síntesis con TextToSpeech de MAUI.
#if ANDROID
        services.AddSingleton<ISpeechInput, Nido.App.Voice.AndroidSpeechInput>();
#else
        services.AddSingleton<ISpeechInput, UnsupportedSpeechInput>();
#endif
        services.AddSingleton<ISpeechOutput, MauiSpeechOutput>();

        // Avisos a la hora de cada tarea: AlarmManager y notificaciones de Android.
#if ANDROID
        services.AddSingleton<IReminderScheduler, Nido.App.Reminders.AndroidReminderScheduler>();
        services.AddSingleton<IMorningSummaryScheduler, Nido.App.Reminders.AndroidMorningSummaryScheduler>();
#else
        services.AddSingleton<IReminderScheduler, NoReminderScheduler>();
        services.AddSingleton<IMorningSummaryScheduler, NoMorningSummaryScheduler>();
#endif

        // Calendario del teléfono, solo lectura.
        services.AddSingleton<CalendarAccess>();
#if ANDROID
        services.AddSingleton<ICalendarReader, Nido.App.Calendar.AndroidCalendarReader>();
#else
        services.AddSingleton<ICalendarReader, NoCalendarReader>();
#endif

        services.AddTransient<TodayViewModel>();
        services.AddTransient<TalkViewModel>();
        services.AddTransient<ListsViewModel>();
        services.AddTransient<ListDetailViewModel>();
        services.AddTransient<AssistantViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<ConfirmTasksViewModel>();
        services.AddTransient<CaptureViewModel>();
        services.AddTransient<WeekViewModel>();

        services.AddTransient<TodayPage>();
        services.AddTransient<TalkPage>();
        services.AddTransient<ListsPage>();
        services.AddTransient<ListDetailPage>();
        services.AddTransient<AssistantPage>();
        services.AddTransient<SettingsPage>();
        services.AddTransient<ConfirmTasksPage>();
        services.AddTransient<CapturePage>();
        services.AddTransient<WeekPage>();
        return services;
    }
}
