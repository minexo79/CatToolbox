using System.Net.Http;
using System.Windows;
using CatToolBox.Core.Meetings;
using CatToolBox.Infrastructure;
using CatToolBox.Infrastructure.Calendar;
using CatToolBox.Infrastructure.Meetings;
using CatToolBox.Infrastructure.Settings;
using CatToolBox.MeetingLab.Diagnostics;
using Microsoft.Extensions.Logging;

namespace CatToolBox.MeetingLab;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        CatToolBox.UI.Theming.ThemeManager.Apply(this, CatToolBox.UI.Theming.UiTheme.Dark, CatToolBox.UI.Theming.AccentPalette.DefaultKey);
        CatToolBox.App.Startup.AppFont.Apply(this);

        var paths = new LabPaths(AppPaths.CreateDefault());
        var seed = paths.Seed();
        paths.EnsureCreated();
        var log = new LogStore(paths.LogDirectory);
        var logging = LoggerFactory.Create(b => b.AddProvider(log));
        var settings = new JsonSettingsService(paths, TimeProvider.System, logging.CreateLogger<JsonSettingsService>());
        if (seed is not null)
            settings.Update(seed);

        DispatcherUnhandledException += (_, args) =>
        {
            log.Add($"{DateTime.Now:HH:mm:ss.fff} [Crash] {args.Exception}");
            args.Handled = true;
        };

        var secrets = new DpapiSecretStore(paths, logging.CreateLogger<DpapiSecretStore>());
        // The waiting time is set per request by TapLlms, so it can be changed while running.
        var llms = new TapLlms(new LlmClientFactory(new HttpClient { Timeout = Timeout.InfiniteTimeSpan }, secrets));
        var sherpa = new SherpaRecognizerFactory(settings);
        var recognizers = new TapRecognizers(sherpa);
        var audio = new TapAudioSources(new WasapiAudioSourceFactory(logging.CreateLogger<WasapiAudioSourceFactory>()));
        var models = new SpeechModelStore(paths, new HttpClient { Timeout = Timeout.InfiniteTimeSpan }, SpeechModelStore.Package);
        var session = new MeetingSession(models, recognizers, audio, llms, settings, paths, TimeProvider.System,
            logging.CreateLogger<MeetingSession>());

        var model = new LabViewModel(session, models, audio, sherpa, recognizers, llms, settings, secrets, paths, log);
        new MainWindow(model).Show();
    }
}
