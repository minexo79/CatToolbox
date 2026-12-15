using System.ComponentModel;

namespace CatToolBox.App.ViewModels.Terminals;

/// <summary>A page that reports its state to the window's shared status bar.</summary>
public interface IPageStatus : INotifyPropertyChanged
{
    string StatusText { get; }

    bool HasError { get; }
}
