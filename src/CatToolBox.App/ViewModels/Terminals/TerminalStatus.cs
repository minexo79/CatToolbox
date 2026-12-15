using CatToolBox.App.Localization;
using CatToolBox.App.Terminals;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.ViewModels.Terminals;

/// <summary>The one-line status both terminal pages show in the status bar: state, error if any, byte counts.</summary>
internal static class TerminalStatus
{
    public static string Text(TransportSession session)
    {
        var translator = Translator.Instance;
        var state = translator.Get($"Terminal.Status.{session.State}");
        var text = session.ErrorKey is { } key ? $"{state} — {translator.Get(key)}" : state;
        return $"{text}    {translator.Get("Terminal.Status.Bytes", session.RxBytes, session.TxBytes)}";
    }

    public static bool HasError(TransportSession session) => session.ErrorKey is not null && session.State == TransportState.Failed;
}
