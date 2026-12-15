using CommunityToolkit.Mvvm.ComponentModel;
using CatToolBox.App.Localization;
using CatToolBox.Core.Services;

namespace CatToolBox.App.ViewModels;

/// <summary>Adds one thing to ObservableObject: showing business-rule errors to the user (in the current language) instead of crashing.</summary>
public abstract partial class ViewModelBase : ObservableObject
{
    [ObservableProperty]
    private string? _errorMessage;

    /// <summary>Runs <paramref name="action"/>; validation / not-found errors become <see cref="ErrorMessage"/>, translated from the exception key.</summary>
    protected async Task RunAsync(Func<Task> action)
    {
        ErrorMessage = null;
        try
        {
            await action();
        }
        catch (CatToolBoxValidationException ex)
        {
            ErrorMessage = Translator.Instance.GetOrDefault(ex.Key, ex.Message, ex.Args);
        }
        catch (CatToolBoxNotFoundException ex)
        {
            ErrorMessage = Translator.Instance.GetOrDefault(ex.Key, ex.Message, ex.Args);
        }
    }
}
