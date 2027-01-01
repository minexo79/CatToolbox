using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using CatToolBox.App.Apify;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.ViewModels;
using CatToolBox.App.Terminals;
using CatToolBox.App.ViewModels.Apify;
using CatToolBox.App.ViewModels.Terminals;
using CatToolBox.App.Views;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Apify;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;
using CatToolBox.Core.Riserbot;
using CatToolBox.Core.Services;
using CatToolBox.Infrastructure;

namespace CatToolBox.App.Diagnostics;

/// <summary>
/// End-to-end check of the real app wiring, run with <c>CatToolBox.App.exe --smoke result.txt</c>.
///
/// It runs in a throw-away folder (never the user's Documents) and walks the product's main path:
///   01 database + seed   02 todo lifecycle   03 a check lists one post and notifies   04 a second check finds nothing new
///   05 the token is stored encrypted   06 every page renders (PNG per page)   07 the log holds no token or post text
///   08 one font everywhere   09 language switch relabels every page, no raw keys   10 no title-bar icon / sidebar mark
///   11 sidebar <-> CurrentPage stay in sync   12 settings.json exists and every change is saved at once
///   13 the colour wheel renders and picking a point yields the right #RRGGBB   14 nothing was logged as an error
///   15 a notification is on screen while the main window is hidden (tray) or minimised
///   18 the settings tabs: five of them, on one line when narrow, a typed value saved when another tab is clicked
///   19 clicking an "Up next" row on the home page opens that todo's details on the todo page
///   20 the home page lists the caught post beside the todos
///   21 a meeting with a fake microphone: start, one sentence, stop, the file has it; the floating button shows the dot
/// Result: one "PASS/FAIL TC-SMOKE-nn" line per step, then "SMOKE PASS" or "SMOKE FAIL", written to the given file;
/// the process exit code is 0 only when everything passed. Apify is replaced by <see cref="FakeApifyClient"/>.
/// 以真實的組裝跑完整條主流程（拋棄式資料夾），結果寫入檔案並以結束碼表示。
/// </summary>
public sealed class SmokeRunner(IServiceProvider services, IAppPaths paths)
{
    private const string Token = "smoke-token-8c1f";

    private readonly StringBuilder _report = new();
    private bool _failed;

    public static string? ParseArgs(string[] args)
    {
        var i = Array.IndexOf(args, "--smoke");
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    public static AppPaths CreateIsolatedPaths() =>
        new(Path.Combine(Path.GetTempPath(), "cattoolbox-smoke-" + Guid.NewGuid().ToString("N")));

    public async Task<bool> RunAsync(string resultFile)
    {
        try
        {
            await CheckDatabaseAsync();
            await CheckTodoLifecycleAsync();
            services.GetRequiredService<MainWindow>().Show();   // as at real startup: a notification needs a shown window
            await CheckPostAlertsAsync();
            await CheckPagesRenderAsync(resultFile);
            await CheckLanguageSwitchAsync();
            await CheckNavigationAsync();
            await CheckSettingsTabsAsync();
            await CheckUpNextAsync();
            await CheckMeetingAsync(resultFile);
            await CheckPhotoOrganizerAsync(resultFile);
            await CheckTerminalWindowsAsync(resultFile);
            CheckSettingsFile();
            CheckColorWheel();
            await CheckNotificationWhileAwayAsync();
            CheckLog();
        }
        catch (Exception ex)
        {
            Record(false, "EXCEPTION", ex.ToString());
        }

        _report.AppendLine(_failed ? "SMOKE FAIL" : "SMOKE PASS");
        await File.WriteAllTextAsync(resultFile, _report.ToString());
        return !_failed;
    }

    // 01 ------------------------------------------------------------------------------------------
    private async Task CheckDatabaseAsync()
    {
        var categories = await services.GetRequiredService<CategoryService>().ListAsync();
        Record(File.Exists(paths.DatabasePath) && categories.Count == 5,
            "TC-SMOKE-01", $"db exists, {categories.Count} categories");
    }

    // 02 ------------------------------------------------------------------------------------------
    private async Task CheckTodoLifecycleAsync()
    {
        var todos = services.GetRequiredService<TodoService>();
        var item = await todos.CreateAsync(new NewTodo("smoke todo", Priority: Priority.High, MessageSourceId: DefaultMessageSources.LineId));
        var open = (await todos.ListAsync(new TodoFilter(View: TodoView.Open))).Any(t => t.Id == item.Id);

        await todos.SetStatusAsync(item.Id, TodoStatus.Done);
        var done = (await todos.ListAsync(new TodoFilter(View: TodoView.Done))).Any(t => t.Id == item.Id);

        await todos.DeleteAsync(item.Id);
        var trashed = (await todos.ListAsync(new TodoFilter(View: TodoView.Trash))).Any(t => t.Id == item.Id);

        await todos.RestoreAsync(item.Id);
        var back = (await todos.ListAsync(new TodoFilter(View: TodoView.All))).Any(t => t.Id == item.Id);

        Record(open && done && trashed && back, "TC-SMOKE-02", $"create={open} done={done} trash={trashed} restore={back}");
    }

    // 03 + 04 + 05 --------------------------------------------------------------------------------
    // Through the view models, like a user: type the settings, press "check now" twice.
    private async Task CheckPostAlertsAsync()
    {
        var settings = services.GetRequiredService<ApifySettingsViewModel>();
        var matches = services.GetRequiredService<MatchesViewModel>();
        var toast = services.GetRequiredService<RecordingToast>();
        settings.SaveToken(Token);
        settings.SourceId = "smoke-task";
        settings.KeywordsText = "photo";

        await matches.CheckNowCommand.ExecuteAsync(null);
        await Idle();
        var listed = matches.Items.Count == 1 && matches.Items[0].OwnerDisplay == "@smoke_club";
        Record(listed && toast.Count == 1, "TC-SMOKE-03",
            $"matches={matches.Items.Count}, notifications={toast.Count}, status='{matches.StatusText}'");

        await matches.CheckNowCommand.ExecuteAsync(null);
        await Idle();
        var newOnSecond = Translator.Instance.Get("Apify.Status.NoNew");
        Record(matches.Items.Count == 1 && toast.Count == 1 && matches.StatusText == newOnSecond, "TC-SMOKE-04",
            $"matches={matches.Items.Count}, notifications={toast.Count}, status='{matches.StatusText}'");

        var tokenFile = Path.Combine(paths.SecretsDirectory, "apify-token");
        var plain = Directory.GetFiles(paths.ApifyDirectory, "*.json").Append(paths.SettingsPath).Where(f => File.ReadAllText(f).Contains(Token)).ToList();
        var encrypted = File.Exists(tokenFile) && !File.ReadAllText(tokenFile).Contains(Token);
        Record(encrypted && plain.Count == 0, "TC-SMOKE-05",
            $"encrypted token file={encrypted}, apify json files holding the token={plain.Count}");
    }

    private static async Task Idle() =>
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

    // 06 ------------------------------------------------------------------------------------------
    private async Task CheckPagesRenderAsync(string resultFile)
    {
        var window = services.GetRequiredService<MainWindow>();
        var vm = services.GetRequiredService<MainViewModel>();
        window.Show();

        var written = new List<string>();
        var fontOffenders = new HashSet<string>();
        // Every page in the dark theme, then again in the light one (file names end in "-light").
        var appSettings = services.GetRequiredService<CatToolBox.Core.Abstractions.ISettingsService>();
        var suffix = "";
        foreach (var theme in new[] { CatToolBox.Core.Abstractions.AppTheme.Dark, CatToolBox.Core.Abstractions.AppTheme.Light })
        {
            appSettings.Update(appSettings.Current with { Theme = theme });
            suffix = theme == CatToolBox.Core.Abstractions.AppTheme.Light ? "-light" : "";
            foreach (var page in Enum.GetValues<AppPage>())
            {
                vm.CurrentPage = page;
                await SnapshotAsync(page.ToString().ToLowerInvariant(), page);
                if (page == AppPage.TextConsole) await CheckFullScreenConsoleAsync(SnapshotAsync);
                if (page == AppPage.Riserbot && Find<Views.Riserbot.RiserbotPageView>(window) is { } riserbot)
                {
                    foreach (var (index, name) in new[] { (1, "launcher"), (2, "calendar"), (3, "swupdate") })
                    {
                        riserbot.Tabs.SelectedIndex = index;
                        await SnapshotAsync($"riserbot-{name}", page);
                    }
                    riserbot.Tabs.SelectedIndex = 0;
                }
                if (page == AppPage.Todos)
                {
                    vm.TodoPage.SelectedTab = TodoPageViewModel.ClassificationTab;
                    await SnapshotAsync("todos-classification", page);
                    vm.TodoPage.SelectedTab = TodoPageViewModel.ListTab;
                }
                if (page != AppPage.Settings || Find<SettingsView>(window) is not { } settingsView)
                    continue;
                // Every tab, its expandable cards open, screen by screen.
                foreach (var (index, name) in new[]
                         {
                             (SettingsPageViewModel.GeneralTab, "general"), (SettingsPageViewModel.TerminalsTab, "terminals"),
                             (SettingsPageViewModel.PostAlertsTab, "postalerts"), (SettingsPageViewModel.RiserbotTab, "riserbot"),
                             (SettingsPageViewModel.MeetingTab, "meeting"),
                             (SettingsPageViewModel.PhotosTab, "photos"), (SettingsPageViewModel.WeatherTab, "weather"),
                         })
                {
                    vm.SettingsPage.SelectedTab = index;
                    await Idle();
                    window.UpdateLayout();
                    foreach (var card in FindAll<CatToolBox.UI.Controls.SettingExpander>(window))
                        card.IsExpanded = true;
                    await SnapshotAsync($"settings-{name}", page);
                    var content = (System.Windows.FrameworkElement)((System.Windows.Controls.TabItem)settingsView.Tabs.Items[index]).Content;
                    var scroller = content as System.Windows.Controls.ScrollViewer ?? FindAll<System.Windows.Controls.ScrollViewer>(content).First();
                    var step = scroller.ViewportHeight * 0.9;
                    for (var part = 1; step > 0 && part * step < scroller.ExtentHeight; part++)
                    {
                        scroller.ScrollToVerticalOffset(part * step);
                        await SnapshotAsync($"settings-{name}-{part}", page);
                    }
                    scroller.ScrollToTop();
                    foreach (var card in FindAll<CatToolBox.UI.Controls.SettingExpander>(window))
                        card.IsExpanded = false;
                }
                vm.SettingsPage.SelectedTab = SettingsPageViewModel.GeneralTab;
            }
        }

        appSettings.Update(appSettings.Current with { Theme = CatToolBox.Core.Abstractions.AppTheme.Dark });

        async Task SnapshotAsync(string name, AppPage page)
        {
            await Idle();
            window.UpdateLayout();
            CollectFontOffenders(window, page, fontOffenders);

            var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(window);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            var file = $"{resultFile}.{name}{suffix}.png";
            await using (var stream = File.Create(file))
                encoder.Save(stream);
            written.Add(Path.GetFileName(file));
        }

        Record(written.All(f => new FileInfo(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(resultFile))!, f)).Length > 1000),
            "TC-SMOKE-06", string.Join(", ", written));

        // 08: every visible text element uses Microsoft JhengHei (FontAwesome icons are the only exception).
        Record(fontOffenders.Count == 0, "TC-SMOKE-08",
            fontOffenders.Count == 0 ? "all text uses Microsoft JhengHei" : "other fonts: " + string.Join("; ", fontOffenders));
    }

    // 18 ------------------------------------------------------------------------------------------
    private async Task CheckSettingsTabsAsync()
    {
        var window = services.GetRequiredService<MainWindow>();
        var vm = services.GetRequiredService<MainViewModel>();
        var store = services.GetRequiredService<IRiserbotSettingsStore>();
        var translator = Translator.Instance;
        var original = translator.Language;

        vm.CurrentPage = AppPage.Settings;
        window.Activate();
        await Idle();
        window.UpdateLayout();
        var view = Find<SettingsView>(window)!;
        var tabs = view.Tabs.Items.OfType<System.Windows.Controls.TabItem>().ToList();

        // Page title, first tab header and first card start at the same x.
        double Left(FrameworkElement element) => Math.Round(element.TranslatePoint(new Point(), view).X);
        var titleText = Translator.Instance.Get("Nav.Settings");
        var edges = new[]
        {
            Left(FindAll<System.Windows.Controls.TextBlock>(view).First(t => t.Text == titleText)),
            Left(FindAll<System.Windows.Controls.TextBlock>(tabs[0]).First()),
            Left(FindAll<CatToolBox.UI.Controls.SettingCard>(view).First()),
        };

        // Too narrow for the English headers: they must stay on one line (the strip scrolls).
        translator.SetLanguage(AppLanguages.English);
        view.Tabs.Width = 200;
        await Idle();
        window.UpdateLayout();
        var rows = tabs.Select(t => Math.Round(t.TranslatePoint(new Point(), view.Tabs).Y)).Distinct().Count();
        view.Tabs.Width = double.NaN;
        translator.SetLanguage(original);

        // Type, then focus another tab header, which is what a click on it does.
        var host = store.Current.Host;
        vm.SettingsPage.SelectedTab = SettingsPageViewModel.RiserbotTab;
        await Idle();
        window.UpdateLayout();
        var focused = view.RiserbotHostBox.Focus();
        view.RiserbotHostBox.Text = "smoke-host";
        tabs[SettingsPageViewModel.GeneralTab].Focus();
        await Idle();
        var saved = store.Current.Host;
        var switched = vm.SettingsPage.SelectedTab == SettingsPageViewModel.GeneralTab;
        store.Update(store.Current with { Host = host });
        vm.CurrentPage = AppPage.Home;

        Record(tabs.Count == 7 && rows == 1 && focused && switched && saved == "smoke-host" && edges.Distinct().Count() == 1, "TC-SMOKE-18",
            $"tabs={tabs.Count}, header rows when narrow={rows}, focused={focused}, switched={switched}, host saved='{saved}', left edges={string.Join('/', edges)}");
    }

    // 21 ------------------------------------------------------------------------------------------
    private async Task CheckMeetingAsync(string resultFile)
    {
        var window = services.GetRequiredService<MainWindow>();
        var vm = services.GetRequiredService<MainViewModel>();
        var fake = services.GetRequiredService<FakeMeeting>();
        var page = vm.Meeting;

        vm.CurrentPage = AppPage.Meeting;
        page.Title = "smoke";
        await page.StartCommand.ExecuteAsync(null);
        var recording = page.IsRecording;
        fake.Say();
        for (var i = 0; i < 100 && page.Lines.Count == 0; i++)
            await Task.Delay(50);
        await Idle();
        window.UpdateLayout();
        await SavePngAsync(window, $"{resultFile}.meeting-recording.png");

        var button = new FloatingButtonWindow(new System.Windows.Controls.ContextMenu(), CatToolBox.Core.Desktop.FloatingPosition.Default);
        button.SetRecording(true);
        button.SetWaiting(true);
        button.Show();
        await Idle();
        await SavePngAsync((FrameworkElement)button.Content, $"{resultFile}.floating-recording.png");
        button.Close();

        await page.StopCommand.ExecuteAsync(null);
        await Idle();
        window.UpdateLayout();
        await SavePngAsync(window, $"{resultFile}.meeting-result.png");
        var view = Find<CatToolBox.App.Views.Meetings.MeetingPageView>(window);
        if (view is not null)
        {
            page.NewMeetingCommand.Execute(null);
            await Idle();
            window.UpdateLayout();
            await SavePngAsync(window, $"{resultFile}.meeting-new.png");
            view.Tabs.SelectedIndex = 1;
            page.RefreshAudio();
            await Idle();
            window.UpdateLayout();
            await SavePngAsync(window, $"{resultFile}.meeting-audio.png");
            view.Tabs.SelectedIndex = 0;
        }

        var files = Directory.Exists(paths.MeetingsDirectory) ? Directory.GetFiles(paths.MeetingsDirectory, "*.md") : [];
        var saved = files.Length == 1 && (await File.ReadAllTextAsync(files[0])).Contains(FakeMeeting.Sentence);
        Record(recording && page.Lines.Count == 1 && saved && !page.IsRecording, "TC-SMOKE-21",
            $"recording={recording}, lines={page.Lines.Count}, files={files.Length}, sentence saved={saved}, problem='{page.ProblemText}'");
        vm.CurrentPage = AppPage.Home;
    }

    // 22 ------------------------------------------------------------------------------------------
    // The photo organizer end to end with generated pictures: archive by date, the burst review on screen, removal to
    // _待刪除, then both undone.
    private async Task CheckPhotoOrganizerAsync(string resultFile)
    {
        var window = services.GetRequiredService<MainWindow>();
        var vm = services.GetRequiredService<MainViewModel>();
        var settings = services.GetRequiredService<ISettingsService>();
        var staging = Directory.CreateDirectory(Path.Combine(paths.Root, "photo-staging")).FullName;
        var output = Directory.CreateDirectory(Path.Combine(paths.Root, "photo-output")).FullName;
        settings.Update(settings.Current with { Photos = settings.Current.Photos with { StagingFolder = staging, OutputFolder = output } });

        // Two real JPGs one second apart (one sharp, one flat) with a RAW beside the first.
        var taken = new DateTime(2026, 12, 25, 10, 0, 0);
        WriteJpeg(Path.Combine(staging, "A.jpg"), taken, sharp: true);
        WriteJpeg(Path.Combine(staging, "B.jpg"), taken.AddSeconds(1), sharp: false);
        File.WriteAllBytes(Path.Combine(staging, "A.cr2"), [1, 2, 3]);
        // A second burst, so the review shows more than one row.
        for (var i = 0; i < 3; i++)
            WriteJpeg(Path.Combine(staging, $"C{i}.jpg"), taken.AddSeconds(60 + i), sharp: i == 0);

        vm.CurrentPage = AppPage.Photos;
        var page = vm.Photos;
        for (var i = 0; i < 100 && page.IsBusy; i++)
            await Task.Delay(100);
        await page.StartCommand.ExecuteAsync(null);
        var day = Path.Combine(output, "261225", "照片");
        var archived = File.Exists(Path.Combine(day, "A.jpg")) && File.Exists(Path.Combine(day, "A.cr2"));

        page.SelectedTab = ViewModels.Photos.PhotosViewModel.ReviewTab;
        var groups = page.Review.Groups;
        var graded = groups.Count == 2 && groups[0].Items[0].IsSuggested && groups[0].Items[1].IsBlurry;
        for (var i = 0; i < 20; i++)   // the thumbnails load in the background
            await Task.Delay(100);
        await Idle();
        window.UpdateLayout();
        var pictures = FindAll<System.Windows.Controls.Image>(Find<Views.Photos.ReviewView>(window)!).Count(x => x.Source is not null);
        // Scrolling by content is what lets the list build only the rows on screen.
        var list = FindAll<System.Windows.Controls.ListBox>(Find<Views.Photos.ReviewView>(window)!).First(x => x.ItemsSource == page.Review.Strip);
        var virtualized = Find<System.Windows.Controls.VirtualizingStackPanel>(list) is not null
            && Find<System.Windows.Controls.ScrollViewer>(list)?.CanContentScroll == true;
        // The name on the card over the picture is read like any other text on the dark background.
        var heading = FindAll<System.Windows.Controls.TextBlock>(Find<Views.Photos.ReviewView>(window)!).First(x => x.Text == page.Review.Current!.Name);
        var ink = (heading.Foreground as SolidColorBrush)?.Color ?? System.Windows.Media.Colors.Black;
        var readable = ink.R > 160 && ink.G > 160 && ink.B > 160 && heading.Opacity == 1;
        await SavePngAsync(window, $"{resultFile}.photos-review.png");

        // The selected state, photographed in Chinese.
        var language = Translator.Instance.Language;
        Translator.Instance.SetLanguage(AppLanguages.TraditionalChinese);
        if (groups.Count == 2)
            await page.Review.ToggleKeepCommand.ExecuteAsync(groups[0].Items[0]);   // keep the sharp one
        await Idle();
        window.UpdateLayout();
        await SavePngAsync(window, $"{resultFile}.photos-selected.png");
        Translator.Instance.SetLanguage(language);

        await page.Review.AskConfirmCommand.ExecuteAsync(null);
        await page.Review.ConfirmCommand.ExecuteAsync(null);
        var bin = Path.Combine(output, "_待刪除", "261225", "照片");
        // The unticked shot of the first burst, and the whole second burst, which has no tick.
        var removed = new[] { "B.jpg", "C0.jpg", "C1.jpg", "C2.jpg" }.All(n => File.Exists(Path.Combine(bin, n)) && !File.Exists(Path.Combine(day, n)))
            && File.Exists(Path.Combine(day, "A.jpg"));
        await page.Review.UndoRemovalCommand.ExecuteAsync(null);
        var restored = File.Exists(Path.Combine(day, "B.jpg")) && File.Exists(Path.Combine(day, "C0.jpg"));
        await page.UndoCommand.ExecuteAsync(null);
        var undone = File.Exists(Path.Combine(staging, "A.cr2")) && page.Pending.Count == 6;

        page.SelectedTab = ViewModels.Photos.PhotosViewModel.OrganizeTab;
        await Idle();
        window.UpdateLayout();
        await SavePngAsync(window, $"{resultFile}.photos-organize.png");
        var viewer = await CheckPhotoViewerAsync(window, resultFile);
        vm.CurrentPage = AppPage.Home;

        Record(viewer.Ok && archived && graded && pictures == 6 &&   // five in the strip and the large one
             virtualized && readable && removed && restored && undone, "TC-SMOKE-22",
            $"archived={archived}, graded={graded}, thumbnails={pictures}, virtualized={virtualized}, heading={ink} at {heading.Opacity}, {viewer.Detail}, removed={removed}, restored={restored}, undone={undone}");
    }

    // A picture larger than the window that claims 72 dpi, as camera files often do: full size must still mean one
    // picture pixel on one screen pixel, and the picture must move when dragged.
    private async Task<(bool Ok, string Detail)> CheckPhotoViewerAsync(Window owner, string resultFile)
    {
        const int width = 3000, height = 2000;
        var file = Path.Combine(paths.Root, "viewer.jpg");
        var pixels = new byte[width * height];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                pixels[y * width + x] = (byte)((x / 4 + y / 4) % 2 == 0 ? 40 : 220);
        var encoder = new JpegBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 72, 72, PixelFormats.Gray8, null, pixels, width)));
        await using (var stream = File.Create(file))
            encoder.Save(stream);

        var viewer = new Views.Photos.PhotoViewerWindow(file) { Owner = owner };
        viewer.Show();
        await Idle();
        var scale = VisualTreeHelper.GetDpi(viewer).DpiScaleX;
        var fitted = viewer.Picture.ActualWidth * scale < width;
        viewer.ToggleSize();
        await Idle();
        viewer.UpdateLayout();
        var shown = viewer.Picture.ActualWidth * scale;
        var (x0, y0) = (viewer.Scroller.HorizontalOffset, viewer.Scroller.VerticalOffset);
        viewer.Pan(new Vector(-120, -80));
        viewer.UpdateLayout();
        var (dx, dy) = (viewer.Scroller.HorizontalOffset - x0, viewer.Scroller.VerticalOffset - y0);
        await SavePngAsync(viewer, $"{resultFile}.photos-viewer.png");
        viewer.ToggleSize();
        await Idle();
        var back = viewer.Picture.ActualWidth * scale < width;
        viewer.Close();

        return (fitted && Math.Abs(shown - width) < 1 && dx == 120 && dy == 80 && back,
            $"viewer: fitted={fitted}, full size={shown:0} of {width} px, panned={dx:0}/{dy:0}, back={back}");
    }

    private static void WriteJpeg(string path, DateTime taken, bool sharp)
    {
        const int size = 400;
        var pixels = new byte[size * size];
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                pixels[y * size + x] = sharp ? (byte)((x / 16 + y / 16) % 2 == 0 ? 40 : 220) : (byte)(x / 4);
        var metadata = new BitmapMetadata("jpg");
        metadata.SetQuery("/app1/ifd/exif/{ushort=36867}", taken.ToString("yyyy:MM:dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
        var encoder = new JpegBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(size, size, 96, 96, PixelFormats.Gray8, null, pixels, size), null, metadata, null));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static async Task SavePngAsync(FrameworkElement element, string file)
    {
        var bitmap = new RenderTargetBitmap((int)element.ActualWidth, (int)element.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        await using var stream = File.Create(file);
        encoder.Save(stream);
    }

    // 19 ------------------------------------------------------------------------------------------
    private async Task CheckUpNextAsync()
    {
        var window = services.GetRequiredService<MainWindow>();
        var vm = services.GetRequiredService<MainViewModel>();

        vm.CurrentPage = AppPage.Home;
        await vm.Home.ReloadAsync();
        await Idle();
        window.UpdateLayout();
        // No open todo yet, one caught post: a cloud on the left only.
        var clouds = string.Join(",", FindAll<FontAwesome.Sharp.IconBlock>(window)
            .Where(i => i.IsVisible && i.Name.EndsWith("Cloud", StringComparison.Ordinal)).Select(i => i.Name));

        await services.GetRequiredService<TodoService>().CreateAsync(new NewTodo("smoke up next"));
        await vm.Home.ReloadAsync();
        await Idle();
        window.UpdateLayout();
        var row = FindAll<System.Windows.Controls.Button>(window).FirstOrDefault(b => b.CommandParameter is TodoItem);
        var alertRows = FindAll<System.Windows.Controls.Button>(window).Count(b => b.CommandParameter is MatchRow);
        Record(alertRows == 1 && clouds == "NoTodosCloud", "TC-SMOKE-20", $"alert rows on the home page={alertRows}, empty-side clouds={clouds}");
        var wanted = (row?.CommandParameter as TodoItem)?.Id;
        row?.Command.Execute(row.CommandParameter);
        await Idle();
        await vm.Todos.WhenIdle;
        await Idle();

        var opened = vm.CurrentPage == AppPage.Todos && wanted is not null && vm.Todos.Selected?.Id == wanted && vm.Todos.Editor.IsOpen;
        Record(opened, "TC-SMOKE-19", $"row found={row is not null}, page={vm.CurrentPage}, editor open={vm.Todos.Editor.IsOpen}");
        vm.Todos.Selected = null;
        vm.CurrentPage = AppPage.Home;
    }

    private static T? Find<T>(DependencyObject node) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if ((child as T ?? Find<T>(child)) is { } found)
                return found;
        }
        return null;
    }

    private static IEnumerable<T> FindAll<T>(DependencyObject node) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is T found)
                yield return found;
            foreach (var deeper in FindAll<T>(child))
                yield return deeper;
        }
    }

    private static void CollectFontOffenders(DependencyObject node, AppPage page, HashSet<string> offenders)
    {
        var family = node switch
        {
            FontAwesome.Sharp.IconBlock => null,   // icon font on purpose
            System.Windows.Controls.TextBlock { Text.Length: > 0 } t => t.FontFamily,   // empty text shows nothing
            System.Windows.Controls.Control c => c.FontFamily,
            _ => null,
        };
        // Icon fonts are exempt: FontAwesome, and the Segoe MDL2 font of the window buttons.
        var isIconFont = family is not null &&
            (family.Source.Contains("MDL2", StringComparison.OrdinalIgnoreCase) ||
             family.Source.Contains("Fluent", StringComparison.OrdinalIgnoreCase) ||
             family.Source.Contains("Awesome", StringComparison.OrdinalIgnoreCase));
        if (family is not null && !isIconFont && !family.Source.Contains("JhengHei", StringComparison.OrdinalIgnoreCase)
            && !family.Source.Contains("YaHei", StringComparison.OrdinalIgnoreCase))
            offenders.Add($"{page}:{node.GetType().Name}[{(node as System.Windows.Controls.TextBlock)?.Text}]={family.Source}");

        // The reverse mistake: an icon glyph (private-use character) drawn with a text font shows as an empty box.
        if (node is System.Windows.Controls.TextBlock { Text.Length: > 0 } glyph && family is not null && !isIconFont &&
            glyph.Text.FirstOrDefault(ch => ch is >= '\uE000' and <= '\uF8FF') is var code and not default(char))
            offenders.Add($"{page}: icon U+{(int)code:X4} drawn with {family?.Source}");

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            CollectFontOffenders(VisualTreeHelper.GetChild(node, i), page, offenders);
    }

    // 09 + 10 -----------------------------------------------------------------------------------
    // Switch to English and back, read the text that is really visible on each page and compare it with literal expectations
    // (an independent oracle: not the dictionaries themselves). A visible text that still looks like a key means a missing translation.
    private async Task CheckLanguageSwitchAsync()
    {
        var window = services.GetRequiredService<MainWindow>();
        var vm = services.GetRequiredService<MainViewModel>();
        var translator = Translator.Instance;
        var original = translator.Language;
        var rawKey = new Regex(@"^[A-Z][A-Za-z]+\.[A-Za-z0-9.]+$");   // "Nav.Todos" is an untranslated key; "Todos" is not

        var expectations = new Dictionary<string, (string[] Sidebar, string SettingsText)>
        {
            [AppLanguages.English] = (["Home", "Todos", "Photo Organizer", "Post alerts", "Serial monitor", "Text console", "Log", "Settings"], "Display language"),
            [AppLanguages.TraditionalChinese] = (["首頁", "待辦", "照片整理", "貼文提醒", "序列埠監看", "終端機連線", "紀錄", "設定"], "顯示語言"),
            [AppLanguages.SimplifiedChinese] = (["首页", "待办", "照片整理", "帖子提醒", "串口监看", "终端连接", "记录", "设置"], "显示语言"),
        };

        var problems = new List<string>();
        foreach (var (language, expected) in expectations)
        {
            translator.SetLanguage(language);
            foreach (var page in Enum.GetValues<AppPage>())
            {
                vm.CurrentPage = page;
                await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                window.UpdateLayout();
                var texts = VisibleTexts(window);

                problems.AddRange(texts.Where(t => rawKey.IsMatch(t)).Select(t => $"{language}/{page}: raw key '{t}'"));
                problems.AddRange(expected.Sidebar.Where(s => !texts.Contains(s)).Select(s => $"{language}/{page}: sidebar text '{s}' missing"));
                if (page == AppPage.Settings && !texts.Contains(expected.SettingsText))
                    problems.Add($"{language}: settings text '{expected.SettingsText}' missing");
            }
        }

        vm.CurrentPage = AppPage.Home;
        translator.SetLanguage(original);
        Record(problems.Count == 0, "TC-SMOKE-09", problems.Count == 0 ? "sidebar and settings follow en, zh-TW and zh-CN, no raw keys" : string.Join("; ", problems));
        // 10: no icon in the title bar, no app mark in the sidebar.
        var appMark = HasIcon(window, FontAwesome.Sharp.IconChar.ClipboardCheck);
        // The library's title bar draws no icon; a window icon would still show on the taskbar as its own.
        Record(window.Icon is null && !appMark, "TC-SMOKE-10",
            $"window icon={window.Icon is not null}, sidebar app mark={appMark}");
    }

    private static bool HasIcon(DependencyObject node, FontAwesome.Sharp.IconChar icon)
    {
        if (node is FontAwesome.Sharp.IconBlock block && block.Icon == icon)
            return true;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            if (HasIcon(VisualTreeHelper.GetChild(node, i), icon))
                return true;
        return false;
    }

    private static HashSet<string> VisibleTexts(DependencyObject root)
    {
        var texts = new HashSet<string>();
        void Walk(DependencyObject node)
        {
            if (node is System.Windows.Controls.TextBlock { IsVisible: true, Text.Length: > 0 } t)
                texts.Add(t.Text);
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                Walk(VisualTreeHelper.GetChild(node, i));
        }
        Walk(root);
        return texts;
    }

    // 11 ------------------------------------------------------------------------------------------
    // The sidebar and MainViewModel.CurrentPage must agree in both directions, and one entry is always selected.
    private async Task CheckNavigationAsync()
    {
        var window = services.GetRequiredService<MainWindow>();
        var vm = services.GetRequiredService<MainViewModel>();
        var nav = window.Nav;
        var items = nav.Items.OfType<Controls.NavItem>().ToList();
        var problems = new List<string>();

        Controls.NavItem? ItemFor(AppPage page) => items.FirstOrDefault(i => i.Page == page);

        // code → UI: setting CurrentPage selects the matching item
        foreach (var page in Enum.GetValues<AppPage>())
        {
            vm.CurrentPage = page;
            await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            if (!ReferenceEquals(nav.SelectedItem, ItemFor(page)))
                problems.Add($"CurrentPage={page} did not select its item");
        }

        // UI → code: selecting an item (like a click) changes CurrentPage
        foreach (var page in Enum.GetValues<AppPage>().Reverse())
        {
            nav.SelectedItem = ItemFor(page);
            await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            if (vm.CurrentPage != page)
                problems.Add($"selecting the {page} item left CurrentPage={vm.CurrentPage}");
        }

        // Ctrl+click on the selected entry deselects it: the page must stay and its entry must be selected again.
        vm.CurrentPage = AppPage.Todos;
        nav.SelectedItem = null;
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        if (vm.CurrentPage != AppPage.Todos || !ReferenceEquals(nav.SelectedItem, ItemFor(AppPage.Todos)))
            problems.Add($"deselecting left CurrentPage={vm.CurrentPage} and no matching entry");

        // The entry cards on the home page: pressing one opens its page and the sidebar follows.
        var home = services.GetRequiredService<HomeViewModel>();
        foreach (var page in new[] { AppPage.Meeting, AppPage.Photos, AppPage.SerialMonitor, AppPage.TextConsole })
        {
            vm.CurrentPage = AppPage.Home;
            home.OpenPageCommand.Execute(page);
            await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            if (vm.CurrentPage != page || !ReferenceEquals(nav.SelectedItem, ItemFor(page)))
                problems.Add($"quick-launch {page}: CurrentPage={vm.CurrentPage}, sidebar in sync={ReferenceEquals(nav.SelectedItem, ItemFor(page))}");
        }

        // The SSH password popup loads and names the account it asks about (it is only shown when connecting over SSH).
        var login = new CatToolBox.App.Views.Terminals.SshLoginDialog("pi.local", 22, "pi", false);
        if (!login.Prompt.Text.Contains("pi@pi.local:22")) problems.Add($"SSH login popup text: '{login.Prompt.Text}'");

        vm.CurrentPage = AppPage.Home;
        Record(problems.Count == 0 && items.Count == Enum.GetValues<AppPage>().Length, "TC-SMOKE-11",
            problems.Count == 0 ? $"{items.Count} sidebar entries stay in sync with CurrentPage, and the home quick-launch cards open their pages" : string.Join("; ", problems));
    }

    // 17 ------------------------------------------------------------------------------------------
    // The extra serial monitor / text console windows: they render, keep their own settings, and closing the main window
    // (with close-to-tray off) hides it instead of taking them down with it.
    private async Task CheckTerminalWindowsAsync(string resultFile)
    {
        var windows = services.GetRequiredService<TerminalWindows>();
        var settings = services.GetRequiredService<ISettingsService>();
        var main = services.GetRequiredService<MainWindow>();
        var problems = new List<string>();

        var monitorWindow = windows.Open(TerminalWindowKind.SerialMonitor);
        var monitor = (SerialMonitorViewModel)monitorWindow.DataContext;
        monitor.HexView = true;
        if (services.GetRequiredService<SerialMonitorViewModel>().HexView) problems.Add("HEX in an extra window changed the main page");
        var time = DateTime.Today.AddHours(9).AddMinutes(54).AddSeconds(37);
        monitor.Session.Rows.Add(new TerminalRow(time, RowDirection.Rx, "", [0x50, 0x4D, 0x58, 0x0E, 0xF0, 0x00, 0x43, 0xFD]));
        monitor.Session.Rows.Add(new TerminalRow(time, RowDirection.Rx, "", [0x9A, 0x42, 0x19, 0x3F, 0xC9, 0xC2, 0x90, 0x85, 0x1E]));
        monitor.Session.Rows.Add(new TerminalRow(time, RowDirection.Tx, "", [0x43, 0x10, 0x78]));
        monitor.Session.Rows.Add(new TerminalRow(time, RowDirection.Info, "Terminal.Error.DeviceLost", []));
        await Shot(monitorWindow, "window-serialmonitor");
        if (Find<CatToolBox.App.Views.Terminals.SerialMonitorView>(monitorWindow) is { } monitorView)
        {
            monitorView.List.SelectedItems.Add(monitor.Session.Rows[2]);
            monitorView.List.SelectedItems.Add(monitor.Session.Rows[0]);
            var copied = monitorView.SelectedRowsText();
            if (copied != string.Join(Environment.NewLine, monitor.Format(monitor.Session.Rows[0]), monitor.Format(monitor.Session.Rows[2])))
                problems.Add($"copying two rows gave \"{copied}\"");
            if (monitorView.List.ContextMenu is not { Items.Count: 2 }) problems.Add("the monitor rows have no right-click menu");
            monitorView.List.UnselectAll();

            var predefined = monitor.Predefined;
            await predefined.ActivateCommand.ExecuteAsync(predefined.Slots[0]);
            predefined.EditName = "Reset";
            predefined.EditData = "AA 55 01";
            predefined.EditHex = true;
            await Shot(monitorWindow, "window-serialmonitor-predefined-edit");
            predefined.SaveEditCommand.Execute(null);
            var commandFile = System.IO.Path.Combine(paths.TerminalsDirectory, "predefine_commands.json");
            if (!File.Exists(commandFile) || !File.ReadAllText(commandFile).Contains("AA 55 01")) problems.Add("the command is not in predefine_commands.json");
            if (services.GetRequiredService<SerialMonitorViewModel>().Predefined.Slots[0].Label != "Reset") problems.Add("the main page did not get the command defined in a window");
            monitorWindow.UpdateLayout();
            await Idle();
            var slotScroller = Find<System.Windows.Controls.ScrollViewer>(monitorView.PredefinedPanel);
            if (slotScroller is null || slotScroller.ScrollableHeight > 0.5) problems.Add($"the twelve predefined buttons do not fit without scrolling ({slotScroller?.ScrollableHeight:0} px over)");
            predefined.CopyAt(0);
            if (monitor.SendText != "AA 55 01" || !monitor.SendAsHex) problems.Add("copy to the send box did not fill it in");
            await Shot(monitorWindow, "window-serialmonitor-predefined");
        }
        else problems.Add("the monitor view was not found");


        var consoleWindow = windows.Open(TerminalWindowKind.TextConsole);
        var console = (TextConsoleViewModel)consoleWindow.DataContext;
        await Task.Delay(500);
        var before = (console.Document.ScreenColumns, console.Document.ScreenRows);
        services.GetRequiredService<SettingsViewModel>().ConsoleFontSize = 26;   // as on the Settings page
        await Task.Delay(700);
        var after = (console.Document.ScreenColumns, console.Document.ScreenRows);
        if (after.ScreenColumns >= before.ScreenColumns) problems.Add($"a larger text size did not reduce the columns: {before} -> {after}");
        var mainMonitor = services.GetRequiredService<SerialMonitorViewModel>();
        var fileBefore = File.ReadAllText(paths.SettingsPath);
        mainMonitor.Settings.BaudRate = 9600;
        if (File.ReadAllText(paths.SettingsPath) != fileBefore)
            problems.Add("terminal or serial settings were saved");
        mainMonitor.Settings.BaudRate = 115200;
        using (var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(paths.SettingsPath)))
            if (json.RootElement.GetProperty("Terminals").GetProperty("ConsoleFontSize").GetInt32() != 26) problems.Add("the text size is not in settings.json");
        console.Document.Append(RowDirection.Rx, "pi@raspberrypi:~ $ uname -a\r\nLinux raspberrypi 6.6.31 aarch64 GNU/Linux\r\npi@raspberrypi:~ $ ");
        await Shot(consoleWindow, "window-textconsole");
        consoleWindow.Activate();
        await Idle();
        consoleWindow.UpdateLayout();
        if (Find<CatToolBox.App.Views.Terminals.TextConsoleView>(consoleWindow) is { } view)
        {
            // where the 7th character of the second line is drawn must map back to that character, and select the word there
            var line = console.Document.Lines.First(l => l.Text.StartsWith("Linux", StringComparison.Ordinal));
            var row = (FrameworkElement)view.Output.ItemContainerGenerator.ContainerFromItem(line);
            var block = Find<System.Windows.Controls.TextBlock>(row)!;
            var start = block.ContentStart;
            while (start.GetPointerContext(System.Windows.Documents.LogicalDirection.Forward) != System.Windows.Documents.TextPointerContext.Text)
                start = start.GetNextContextPosition(System.Windows.Documents.LogicalDirection.Forward);
            var rect = start.GetPositionAtOffset(6)!.GetCharacterRect(System.Windows.Documents.LogicalDirection.Forward);
            var at = view.PointAt(block.TranslatePoint(new Point(rect.X + 1, rect.Y + rect.Height / 2), view.Output));
            if (at != new ConsolePoint(line, 6)) problems.Add($"the mouse position mapped to column {at?.Column} of \"{at?.Line.Text}\", expected 6");
            if (at is { } point) console.Document.SelectWord(point);
            if (console.Document.SelectedText() != "raspberrypi") problems.Add($"double-click selection was \"{console.Document.SelectedText()}\"");
            await Shot(consoleWindow, "window-textconsole-selection");
            console.Document.ClearSelection();
            if ((view.Output.Parent as FrameworkElement)?.Parent is not System.Windows.Controls.Border { ContextMenu.Items.Count: 5 })
                problems.Add("the console has no right-click menu");
        }
        else problems.Add("the console view was not found");

        console.NewWindowCommand.Execute(null);
        await Idle();
        if (windows.OpenWindows is not [_, _, { DataContext: TextConsoleViewModel } another]) problems.Add("the new-window button of the console did not open a console");
        else another.Close();
        monitor.NewWindowCommand.Execute(null);
        await Idle();
        if (windows.OpenWindows is not [_, _, { DataContext: SerialMonitorViewModel } second]) problems.Add("the new-window button of the monitor did not open a monitor");
        else second.Close();

        monitor.Settings.BaudRate = 57600;
        monitor.SaveSettings();
        using (var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(paths.SettingsPath)))
            if (json.RootElement.GetProperty("Terminals").GetProperty("Serial").GetProperty("BaudRate").GetInt32() != 57600) problems.Add("Save settings did not write the baud rate");
        var reopened = windows.Open(TerminalWindowKind.SerialMonitor);
        if (((SerialMonitorViewModel)reopened.DataContext).Settings.BaudRate != 57600) problems.Add("a new window did not start from the saved settings");
        reopened.Close();
        await Idle();


        var original = settings.Current;
        settings.Update(original with { CloseToTray = false });
        main.Show();
        main.Close();
        await Idle();
        if (main.IsVisible || !monitorWindow.IsVisible || !consoleWindow.IsVisible)
            problems.Add($"closing main with windows open: main visible={main.IsVisible}, monitor={monitorWindow.IsVisible}, console={consoleWindow.IsVisible}");
        services.GetRequiredService<Services.MainWindowController>().ShowMain();   // showing it again cancels "exit after the last window"
        monitorWindow.Close();
        consoleWindow.Close();
        await Idle();
        if (windows.OpenWindows.Count != 0) problems.Add($"{windows.OpenWindows.Count} windows still listed after closing");
        settings.Update(original);

        Record(problems.Count == 0, "TC-SMOKE-17",
            problems.Count == 0 ? $"two extra windows render, keep their own settings, connection settings are saved only by Save settings, the new-window buttons work, text can be selected, the text size is saved, and they survive the main window closing; text size 13 -> 26: {before} -> {after}" : string.Join("; ", problems));

        static T? Find<T>(DependencyObject root) where T : DependencyObject
        {
            if (root is T hit) return hit;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                if (Find<T>(VisualTreeHelper.GetChild(root, i)) is { } found) return found;
            return null;
        }

        async Task Shot(Window window, string name)
        {
            await Idle();
            window.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(window);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            await using var stream = File.Create($"{resultFile}.{name}.png");
            encoder.Save(stream);
        }
    }

    // 12 ------------------------------------------------------------------------------------------
    // The settings file must exist after startup, and a change made through the settings view model must be on disk at once.
    private void CheckSettingsFile()
    {
        var existed = File.Exists(paths.SettingsPath);
        var settings = services.GetRequiredService<SettingsViewModel>();
        var wanted = settings.ToastSeconds == 9 ? 10 : 9;

        settings.ToastSeconds = wanted;

        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(paths.SettingsPath));
        var stored = json.RootElement.GetProperty("ToastSeconds").GetInt32();
        Record(existed && stored == wanted, "TC-SMOKE-12", $"settings.json existed at startup={existed}; changed ToastSeconds to {wanted}, file now holds {stored}");
    }

    // 13 ------------------------------------------------------------------------------------------
    // The wheel must really draw, and picking a point must give the colour the maths says (red at the right rim, etc.).
    private void CheckColorWheel()
    {
        var wheel = new CatToolBox.App.Controls.ColorWheel();
        wheel.Measure(new Size(400, 400));
        wheel.Arrange(new Rect(wheel.DesiredSize));
        wheel.UpdateLayout();

        var width = (int)Math.Ceiling(wheel.DesiredSize.Width);
        var height = (int)Math.Ceiling(wheel.DesiredSize.Height);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(wheel);
        var pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);
        var colours = new HashSet<int>();
        var painted = 0;
        for (var i = 0; i < pixels.Length; i += 4)
            if (pixels[i + 3] > 0)
            {
                painted++;
                colours.Add((pixels[i] << 16) | (pixels[i + 1] << 8) | pixels[i + 2]);
            }

        var radius = CatToolBox.App.Controls.ColorWheel.Diameter / 2;
        wheel.PickAt(new Point(radius * 2, radius));                       // the right rim: hue 0, saturation 1
        var rim = CatToolBox.App.Colors.ColorMath.ToHex(wheel.Color);

        var field = new CatToolBox.App.Controls.ColorField { Hex = "#00FF00" };
        var category = services.GetRequiredService<CategoriesViewModel>();
        System.Windows.Data.BindingOperations.SetBinding(field, CatToolBox.App.Controls.ColorField.HexProperty,
            new System.Windows.Data.Binding(nameof(CategoriesViewModel.EditColor)) { Source = category, Mode = System.Windows.Data.BindingMode.TwoWay });
        field.Hex = "#00FF00";                                             // full brightness (the bound EditColor started darker)
        field.WheelControl.PickAt(new Point(radius, 0));                 // the top rim: hue 90, saturation 1
        var expected = CatToolBox.App.Colors.ColorMath.ToHex(CatToolBox.App.Colors.ColorMath.FromHsv(90, 1, 1));

        Record(painted > 20000 && colours.Count > 500 && rim == "#FF0000" && field.Hex == expected && category.EditColor == expected,
            "TC-SMOKE-13", $"wheel painted {painted} px in {colours.Count} colours; right rim={rim}; top rim={field.Hex} (expected {expected}); bound EditColor={category.EditColor}");
    }

    // 16 ------------------------------------------------------------------------------------------
    // A full-screen program (a whiptail dialog as raspi-config draws it) must come out as a lined-up grid with a box and a highlighted row.
    private async Task CheckFullScreenConsoleAsync(Func<string, AppPage, Task> snapshot)
    {
        var console = services.GetRequiredService<TextConsoleViewModel>();
        await Task.Delay(400);   // the view fits the grid to its size after a short pause
        await Idle();

        var document = console.Document;
        document.Append(RowDirection.Rx,
            "\e[?1049h\e[H\e[2J\e[44;37m\e[1;1H Raspberry Pi Software Configuration Tool (raspi-config) \e[0m"
            + "\e(0\e[3;5Hlqqqqqqqqqqqqqqqqqqqqqqqqqqk\e[4;5Hx\e(B\e[41;37m 1 System Options          \e[0m\e(0x"
            + "\e[5;5Hx\e(B 2 Display Options         \e(0x\e[6;5Hmqqqqqqqqqqqqqqqqqqqqqqqqqqj\e(B\e[?25l");
        await snapshot("textconsole-fullscreen", AppPage.TextConsole);

        var lines = document.Lines.Select(l => l.Text).ToArray();
        var ok = document.IsFullScreen && lines.Length == document.ScreenRows
                 && lines[2].StartsWith("    ┌") && lines[3].Contains("│ 1 System Options") && lines[5].StartsWith("    └");
        Record(ok, "TC-SMOKE-16", $"grid {document.ScreenColumns}x{document.ScreenRows}, {lines.Length} rows, box drawn={lines[2].StartsWith("    ┌")}");

        document.Append(RowDirection.Rx, "\e[?25h\e[?1049l");
    }

    // 15 ------------------------------------------------------------------------------------------
    // The app usually sits in the tray, so a notification must be visible with the main window hidden or minimised.
    private async Task CheckNotificationWhileAwayAsync()
    {
        var window = services.GetRequiredService<MainWindow>();
        var toast = services.GetRequiredService<Services.IToastService>();
        var results = new List<string>();
        var ok = true;
        foreach (var state in new[] { "hidden", "minimised" })
        {
            var before = Application.Current.Windows.OfType<Window>().ToHashSet();
            if (state == "hidden")
                window.Hide();
            else
            {
                window.Show();
                window.WindowState = WindowState.Minimized;
            }
            toast.Show("smoke", state, () => { });
            await Task.Delay(1500);

            // A native Windows toast is not a WPF window: it must not depend on (or add to) the app's own windows.
            var noExtraWindow = Application.Current.Windows.OfType<Window>().All(before.Contains);
            ok &= noExtraWindow;
            results.Add($"{state}={noExtraWindow}");
        }

        window.Show();
        window.WindowState = WindowState.Normal;
        // The detached notification window must not keep the process alive after the main window really closes.
        var endsWithMain = Application.Current.ShutdownMode == ShutdownMode.OnMainWindowClose && Application.Current.MainWindow == window;
        Record(ok && endsWithMain, "TC-SMOKE-15", $"native notification opens no WPF window: {string.Join(", ", results)}; app ends with the main window={endsWithMain}");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsIconic(nint window);

    // 07 ------------------------------------------------------------------------------------------
    private void CheckLog()
    {
        var logFile = Directory.GetFiles(paths.LogDirectory, "cattoolbox-*.log").FirstOrDefault();
        if (logFile is null)
        {
            Record(false, "TC-SMOKE-07", "no log file");
            return;
        }

        string text;
        using (var stream = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var reader = new StreamReader(stream))
            text = reader.ReadToEnd();

        var leaks = text.Contains(Token) || text.Contains("SMOKECAPTION");
        Record(text.Length > 0 && !leaks, "TC-SMOKE-07", $"log {text.Length} bytes, holds token or post text={leaks}");
        var lines = text.Split('\n');
        // The line after an error names the exception.
        var errors = lines.Select((l, i) => l.Contains("[ERR]") ? $"{l.Trim()} {(i + 1 < lines.Length ? lines[i + 1].Trim() : "")}" : null).OfType<string>().ToList();
        Record(errors.Count == 0, "TC-SMOKE-14", errors.Count == 0 ? "no errors logged" : string.Join("; ", errors));
    }

    private void Record(bool ok, string id, string detail)
    {
        _failed |= !ok;
        _report.AppendLine($"{(ok ? "PASS" : "FAIL")} {id}: {detail}");
    }
}
