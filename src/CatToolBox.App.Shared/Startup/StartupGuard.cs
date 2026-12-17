using CatToolBox.App.Localization;
using Serilog;

namespace CatToolBox.App.Startup;

/// <summary>
/// Runs the app's startup. If it throws, there is no window yet, so the app would otherwise stay alive invisibly
/// (and keep the single-instance mutex): log the error, tell the user, and exit.
/// 啟動失敗時：寫 log、告訴使用者、結束程式，不留下看不見的 process。
/// </summary>
public static class StartupGuard
{
    /// <returns>True if <paramref name="startup"/> completed; false if it threw and an exit was requested.</returns>
    public static async Task<bool> RunAsync(Func<Task> startup, string logDirectory, Action<string> showError, Action<int> shutdown)
    {
        try
        {
            await startup();
            return true;
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Startup failed");
            try
            {
                showError(Translator.Instance.Get("Startup.Failed", ex.Message, logDirectory));
            }
            catch (Exception dialogError)
            {
                Log.Error(dialogError, "Could not show the startup error");
            }

            shutdown(1);
            return false;
        }
    }
}
