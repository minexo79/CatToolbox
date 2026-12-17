namespace CatToolBox.App.Services;

/// <summary>Shows a short-lived notification; clicking it runs <c>onClick</c> on the UI thread. Safe to call from any thread.</summary>
public interface IToastService
{
    /// <param name="imageUrl">Optional picture (a post photo), shown large inside the notification.</param>
    void Show(string title, string message, Action onClick, string? imageUrl = null);
}
