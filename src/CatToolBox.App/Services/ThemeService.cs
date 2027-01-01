using System.Windows;
using CatToolBox.Core.Abstractions;
using CatToolBox.UI.Theming;
using Microsoft.Win32;

namespace CatToolBox.App.Services;

/// <summary>Keeps the colours in step with the settings, and with Windows while the theme is set to follow it.</summary>
public sealed class ThemeService(ISettingsService settings) : IDisposable
{
    private Application? _app;

    public static UiTheme Resolve(AppTheme choice, UiTheme system) => choice switch
    {
        AppTheme.Light => UiTheme.Light,
        AppTheme.Dark => UiTheme.Dark,
        _ => system,
    };

    public void Start(Application app)
    {
        _app = app;
        settings.Changed += OnChanged;
        SystemEvents.UserPreferenceChanged += OnSystemChanged;
        Apply(force: true);
    }

    public void Dispose()
    {
        settings.Changed -= OnChanged;
        SystemEvents.UserPreferenceChanged -= OnSystemChanged;   // a static event would keep this alive
    }

    private void OnChanged(object? sender, EventArgs e) => _app?.Dispatcher.Invoke(() => Apply(force: false));

    private void OnSystemChanged(object sender, UserPreferenceChangedEventArgs e) => _app?.Dispatcher.BeginInvoke(() => Apply(force: false));

    // Settings are saved often; the palette is only swapped when the colours actually change.
    private void Apply(bool force)
    {
        var current = settings.Current;
        var theme = Resolve(current.Theme, ThemeManager.SystemTheme());
        if (force || theme != ThemeManager.Current || current.AccentColor != ThemeManager.AccentKey)
            ThemeManager.Apply(_app!, theme, current.AccentColor);
    }
}
