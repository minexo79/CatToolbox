using CatToolBox.App.Services;

namespace CatToolBox.App.Diagnostics;

/// <summary>Counts the notifications of a smoke run and still shows each one for real.</summary>
public sealed class RecordingToast(NotificationsToast toast) : IToastService
{
    public int Count { get; private set; }

    public void Show(string title, string message, Action onClick)
    {
        Count++;
        toast.Show(title, message, onClick);
    }
}
