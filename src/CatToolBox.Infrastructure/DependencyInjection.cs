using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Apify;
using CatToolBox.Infrastructure.Apify;
using CatToolBox.Core.Meetings;
using CatToolBox.Infrastructure.Meetings;
using CatToolBox.Core.Services;
using CatToolBox.Infrastructure.Persistence;
using CatToolBox.Infrastructure.Settings;

namespace CatToolBox.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers persistence, settings and the Core services.</summary>
    public static IServiceCollection AddCatToolBox(this IServiceCollection services, IAppPaths paths)
    {
        services.AddSingleton(paths);
        services.TryAddSingleton(TimeProvider.System);

        services.AddDbContextFactory<CatToolBoxDbContext>(o => o.UseSqlite($"Data Source={paths.DatabasePath}"));
        services.AddSingleton<DatabaseInitializer>();

        // Photo organizer: its own database, so the todo database is never touched by it
        services.AddDbContextFactory<Photos.PhotoDbContext>(o => o.UseSqlite($"Data Source={paths.PhotoDatabasePath}"));
        services.AddSingleton<Photos.PhotoDatabaseInitializer>();
        services.AddSingleton<CatToolBox.Core.Photos.IPhotoRepository, Photos.PhotoRepository>();
        services.AddSingleton<CatToolBox.Core.Photos.IStagingScanner>(_ => new Photos.StagingScanner());
        services.AddSingleton<CatToolBox.Core.Photos.IMediaDateReader, Photos.MediaDateReader>();
        services.AddSingleton<CatToolBox.Core.Photos.IMediaArchiver, Photos.MediaArchiver>();
        services.AddSingleton<CatToolBox.Core.Photos.ISharpnessScorer, Photos.SharpnessScorer>();
        services.AddSingleton<CatToolBox.Core.Photos.PhotoArchiveService>();
        services.AddSingleton<CatToolBox.Core.Photos.PhotoAnalysisService>();
        services.AddSingleton<CatToolBox.Core.Photos.PhotoRemovalService>();

        services.AddSingleton<ITodoRepository, TodoRepository>();
        services.AddSingleton<ICategoryRepository, CategoryRepository>();
        services.AddSingleton<IMessageSourceRepository, MessageSourceRepository>();

        services.AddSingleton<ISettingsService, JsonSettingsService>();

        services.AddSingleton<TodoService>();
        services.AddSingleton<CategoryService>();
        services.AddSingleton<MessageSourceService>();

        services.AddSingleton<IApifyClient>(_ => new ApifyClient(
            new HttpClient { BaseAddress = new Uri("https://api.apify.com/v2/"), Timeout = TimeSpan.FromSeconds(60) }));
        services.AddSingleton<IApifySettingsStore, ApifySettingsStore>();
        services.AddSingleton<IPostStore, PostStore>();
        services.AddSingleton<CatToolBox.Core.Riserbot.IRiserbotSettingsStore, Riserbot.RiserbotSettingsStore>();
        services.AddSingleton<CatToolBox.Core.Riserbot.ILauncherStore, Riserbot.LauncherStore>();
        services.AddSingleton<ApifyCheckService>();

        services.AddSingleton<ISecretStore, Calendar.DpapiSecretStore>();
        services.AddSingleton<CatToolBox.Core.Calendar.ICalendarCache, Calendar.CalendarCache>();
        services.AddSingleton<CatToolBox.Core.Calendar.ICalendarSource, Calendar.GoogleCalendarSource>();
        services.AddSingleton<CatToolBox.Core.Calendar.ICalendarSource, Calendar.OutlookCalendarSource>();
        services.AddSingleton<CatToolBox.Core.Calendar.ICalendarSource>(sp => new Calendar.CalDavCalendarSource(
            sp.GetRequiredService<ISettingsService>(), sp.GetRequiredService<ISecretStore>(), sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton(sp => sp.GetServices<CatToolBox.Core.Calendar.ICalendarSource>().OfType<Calendar.CalDavCalendarSource>().Single());

        // Meeting notes. A download or a slow model may take long, so these clients have their own timeouts.
        services.AddSingleton<ISpeechModelStore>(_ => new SpeechModelStore(paths,
            new HttpClient { Timeout = Timeout.InfiniteTimeSpan }, SpeechModelStore.Package));
        services.AddSingleton<ILlmClientFactory>(sp => new LlmClientFactory(
            new HttpClient { Timeout = TimeSpan.FromSeconds(120) }, sp.GetRequiredService<ISecretStore>()));
        services.AddSingleton<ISpeechRecognizerFactory, SherpaRecognizerFactory>();
        // The meeting page reads levels and mutes through the same object the session records from.
        services.AddSingleton(sp => new MonitoredAudioSources(ActivatorUtilities.CreateInstance<WasapiAudioSourceFactory>(sp)));
        services.AddSingleton<IAudioSourceFactory>(sp => sp.GetRequiredService<MonitoredAudioSources>());
        services.AddSingleton<IAudioMonitor>(sp => sp.GetRequiredService<MonitoredAudioSources>());
        services.AddSingleton<MeetingSession>();

        services.AddSingleton<CatToolBox.Core.Terminals.IKnownHostsStore, Terminals.KnownHostsStore>();
        services.AddSingleton<CatToolBox.Core.Terminals.IPredefinedCommandStore, Terminals.PredefinedCommandStore>();
        services.AddSingleton<CatToolBox.Core.Terminals.ISerialPortCatalog, Terminals.SerialPortCatalog>();
        services.AddSingleton<CatToolBox.Core.Terminals.ITransportFactory, Terminals.TransportFactory>(); // IHostKeyPrompt comes from the App
        return services;
    }
}
