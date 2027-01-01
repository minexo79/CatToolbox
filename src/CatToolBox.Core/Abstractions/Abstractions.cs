using CatToolBox.Core.Apify;
using CatToolBox.Core.Desktop;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;
using CatToolBox.Core.Meetings;

namespace CatToolBox.Core.Abstractions;

/// <summary>Query options for the todo list.</summary>
public sealed record TodoFilter(
    string? SearchText = null,
    TodoView View = TodoView.Open,
    Priority? Priority = null,
    Guid? CategoryId = null,
    bool UncategorizedOnly = false);

public interface ITodoRepository
{
    /// <summary>Returns todos ordered: open first, priority desc, due date asc (nulls last), created desc.</summary>
    Task<IReadOnlyList<TodoItem>> ListAsync(TodoFilter filter, CancellationToken ct = default);

    /// <summary>Finds a todo including soft-deleted ones (needed for restore).</summary>
    Task<TodoItem?> GetAsync(Guid id, CancellationToken ct = default);

    Task AddAsync(TodoItem item, CancellationToken ct = default);
    Task UpdateAsync(TodoItem item, CancellationToken ct = default);
}

public interface ICategoryRepository
{
    Task<IReadOnlyList<Category>> ListAsync(CancellationToken ct = default);
    Task AddAsync(Category category, CancellationToken ct = default);
    Task UpdateAsync(Category category, CancellationToken ct = default);

    /// <summary>Deletes the category; todos using it become uncategorised (they are kept).</summary>
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}

public interface IMessageSourceRepository
{
    Task<IReadOnlyList<MessageSource>> ListAsync(CancellationToken ct = default);
    Task AddAsync(MessageSource source, CancellationToken ct = default);
    Task UpdateAsync(MessageSource source, CancellationToken ct = default);

    /// <summary>Deletes the source; todos using it lose their source (they are kept).</summary>
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}

/// <summary>Light or dark; <see cref="System"/> follows what Windows is set to for apps.</summary>
public enum AppTheme { System, Light, Dark }

/// <summary>The 24 accent colours by name, in tin order. The colour values are the UI library's; a test keeps the two lists alike.</summary>
public static class AccentColors
{
    public const string Default = "red";   // the red of the app icon

    public static IReadOnlyList<string> Keys { get; } =
    [
        "golden-brown", "dark-brown", "black", "brown", "dark-green", "green", "yellow-green", "ultramarine",
        "blue", "sky-blue", "aqua", "grey", "white", "pink", "peach", "yellow",
        "marigold", "orange", "vermilion", "red", "magenta", "purple", "violet", "indigo",
    ];
}

/// <summary>The two UI languages the app ships with.</summary>
public static class AppLanguages
{
    public const string TraditionalChinese = "zh-TW";
    public const string SimplifiedChinese = "zh-CN";
    public const string English = "en";

    public static IReadOnlyList<string> Supported { get; } = [TraditionalChinese, SimplifiedChinese, English];

    /// <summary>First run follows Windows.</summary>
    public static string Default => ForCulture(System.Globalization.CultureInfo.CurrentUICulture);

    /// <summary>Chinese in simplified characters (China, Singapore, zh-Hans) → zh-CN, other Chinese → zh-TW, the rest → English.</summary>
    public static string ForCulture(System.Globalization.CultureInfo culture)
    {
        if (culture.TwoLetterISOLanguageName != "zh")
            return English;
        var name = culture.Name;
        return name.Contains("Hans", StringComparison.OrdinalIgnoreCase) || name is "zh-CN" or "zh-SG" or "zh-CHS"
            ? SimplifiedChinese : TraditionalChinese;
    }
}

/// <summary>Which cat the home page shows. Each breed has a happy, blank and sad picture (Assets/Cat/{breed}-{mood}.png).</summary>
public enum CatBreed
{
    Orange,
    Calico,
    White,
    Tabby,
    Tuxedo,
    Black,
}

/// <summary>How the todo list is shown.</summary>
public enum TodoLayout
{
    Cards,
    Table,
}

/// <summary>User preferences persisted in settings.json.</summary>
public sealed record AppSettings
{
    /// <summary>Todo list as cards or as a table.</summary>
    public TodoLayout TodoLayout { get; init; } = TodoLayout.Cards;

    /// <summary>One of <see cref="AppLanguages.Supported"/>.</summary>
    public string Language { get; init; } = AppLanguages.Default;

    public AppTheme Theme { get; init; } = AppTheme.Light;

    /// <summary>One of <see cref="AccentColors.Keys"/>.</summary>
    public string AccentColor { get; init; } = AccentColors.Default;

    /// <summary>The cat on the home page.</summary>
    public CatBreed CatBreed { get; init; } = CatBreed.Orange;

    public int ToastSeconds { get; init; } = 6;
    public bool CloseToTray { get; init; } = true;

    /// <summary>The bookmark-shaped button that stays on a screen edge and opens the tray menu.</summary>
    public bool ShowFloatingButton { get; init; }

    /// <summary>Where it was last let go; null until it has been moved.</summary>
    public FloatingPosition? FloatingButtonPosition { get; init; }

    /// <summary>Look on GitHub for a newer release at start-up and once a day, and say so in a notification.</summary>
    public bool CheckForUpdates { get; init; } = true;

    /// <summary>The release tag the user was last told about, so one release is announced once.</summary>
    public string LastNotifiedUpdate { get; init; } = "";

    /// <summary>The post-alert tool. The token is not here; it is stored encrypted on its own.</summary>
    public ApifySettings Apify { get; init; } = new();

    /// <summary>The RiserBot desktop agent. The token is stored encrypted on its own.</summary>
    public CatToolBox.Core.Riserbot.RiserbotSettings Riserbot { get; init; } = new();

    /// <summary>The serial monitor and text console pages. Secrets are stored separately.</summary>
    public CatToolBox.Core.Terminals.TerminalSettings Terminals { get; init; } = new();

    /// <summary>Calendar accounts shown on the RiserBot. Secrets and tokens are stored encrypted on their own.</summary>
    public CatToolBox.Core.Calendar.CalendarSettings Calendar { get; init; } = new();

    /// <summary>Meeting notes: which LLM summarises them. API keys are stored encrypted on their own.</summary>
    public MeetingSettings Meeting { get; init; } = new();
    /// <summary>The weather place and units.</summary>
    public CatToolBox.Core.Weather.WeatherSettings Weather { get; init; } = new();

    /// <summary>The photo organizer.</summary>
    public CatToolBox.Core.Photos.PhotoSettings Photos { get; init; } = new();

    /// <summary>Returns a copy with every value forced into its allowed range.</summary>
    public AppSettings Normalize() => this with
    {
        Language = AppLanguages.Supported.Contains(Language) ? Language : AppLanguages.Default,
        TodoLayout = Enum.IsDefined(TodoLayout) ? TodoLayout : TodoLayout.Cards,
        Theme = Enum.IsDefined(Theme) ? Theme : AppTheme.Light,
        AccentColor = AccentColors.Keys.Contains(AccentColor) ? AccentColor : AccentColors.Default,
        CatBreed = Enum.IsDefined(CatBreed) ? CatBreed : CatBreed.Orange,
        ToastSeconds = Math.Clamp(ToastSeconds, 2, 60),
        Apify = (Apify ?? new()).Normalize(),
        Riserbot = (Riserbot ?? new()).Normalize(),
        Terminals = (Terminals ?? new()).Normalize(),
        Calendar = (Calendar ?? new()).Normalize(),
        Meeting = (Meeting ?? new()).Normalize(),
        FloatingButtonPosition = FloatingButtonPosition?.Normalize(),
        Photos = (Photos ?? new()).Normalize(),
        Weather = (Weather ?? new()).Normalize(),
    };
}

public interface ISettingsService
{
    AppSettings Current { get; }
    void Update(AppSettings settings);
    event EventHandler? Changed;
}
