using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Localization;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.ViewModels.Terminals;

/// <summary>One button of the predefined-commands panel. <see cref="Index"/> counts over all pages.</summary>
public sealed record CommandSlot(int Index, string Shortcut, PredefinedCommand? Command)
{
    public bool IsDefined => Command is not null;

    public string Label => Command is null ? Translator.Instance.Get("Terminal.Predefined.Empty")
        : string.IsNullOrWhiteSpace(Command.Name) ? Command.Data : Command.Name;

    public string? Tip => Command is null ? null : (Command.Hex ? "HEX  " : "") + Command.Data;
}

/// <summary>
/// The predefined-commands panel of the serial monitor: pages of twelve buttons, one per function key. The commands come
/// from the shared store; which page is showing belongs to this monitor.
/// </summary>
public sealed partial class PredefinedCommandsViewModel : ObservableObject, IDisposable
{
    public const int PageSize = 12;
    public const int PageCount = 10;

    private readonly IPredefinedCommandStore _store;
    private readonly Func<PredefinedCommand, Task> _send;
    private readonly Action<PredefinedCommand> _copyToSendBox;
    private readonly EventHandler _reload;
    private int _page = 1;
    private int _editing = -1;

    public PredefinedCommandsViewModel(IPredefinedCommandStore store, Func<PredefinedCommand, Task> send, Action<PredefinedCommand> copyToSendBox)
    {
        _store = store;
        _send = send;
        _copyToSendBox = copyToSendBox;
        _reload = (_, _) => Reload();
        store.Changed += _reload;
        Translator.Instance.LanguageChanged += _reload;
        Reload();
    }

    [ObservableProperty] private IReadOnlyList<CommandSlot> _slots = [];
    public IReadOnlyList<int> Pages { get; } = [.. Enumerable.Range(1, PageCount)];

    /// <summary>The page that is showing, counted from 1.</summary>
    public int Page
    {
        get => _page;
        set
        {
            if (value < 1 || value == _page) return;   // a combo box reports 0 while its list is being replaced
            _page = value;
            Reload();
        }
    }


    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private string _editName = "";
    [ObservableProperty] private string _editData = "";
    [ObservableProperty] private bool _editHex;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EditErrorText))]
    private string? _editError;

    public string? EditErrorText => EditError is null ? null : Translator.Instance.Get(EditError);

    private void Reload()
    {
        _page = Math.Clamp(_page, 1, PageCount);
        var first = (_page - 1) * PageSize;
        Slots = [.. Enumerable.Range(first, PageSize).Select(i => new CommandSlot(i, $"F{i - first + 1}", _store.Get(i)))];
        OnPropertyChanged(nameof(Page));
        PreviousPageCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
    }

    private bool CanGoBack() => _page > 1;

    private bool CanGoOn() => _page < PageCount;

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void PreviousPage() => Page--;

    [RelayCommand(CanExecute = nameof(CanGoOn))]
    private void NextPage() => Page++;

    /// <summary>A click on a button: sends its command, or opens the editor when the slot is empty.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ActivateAsync(CommandSlot slot)
    {
        if (slot.Command is { } command) await _send(command);
        else Edit(slot);
    }

    [RelayCommand]
    private Task SendSlotAsync(CommandSlot slot) => slot.Command is { } command ? _send(command) : Task.CompletedTask;

    [RelayCommand]
    private void CopyToSendBox(CommandSlot slot)
    {
        if (slot.Command is { } command) _copyToSendBox(command);
    }

    /// <summary>Shift+F1…F12: sends the command of the n-th button (from 0) on the page that is showing.</summary>
    public Task SendAtAsync(int position) => position >= 0 && position < Slots.Count ? SendSlotAsync(Slots[position]) : Task.CompletedTask;

    /// <summary>Alt+Shift+F1…F12: puts the command of the n-th button into the send box.</summary>
    public void CopyAt(int position)
    {
        if (position >= 0 && position < Slots.Count) CopyToSendBox(Slots[position]);
    }

    [RelayCommand]
    private void Edit(CommandSlot slot)
    {
        _editing = slot.Index;
        EditName = slot.Command?.Name ?? "";
        EditData = slot.Command?.Data ?? "";
        EditHex = slot.Command?.Hex ?? false;
        EditError = null;
        IsEditing = true;
    }

    [RelayCommand]
    private void Remove(CommandSlot slot) => _store.Set(slot.Index, null);

    [RelayCommand]
    private void SaveEdit()
    {
        if (EditData.Length == 0)
        {
            EditError = "Terminal.Predefined.DataRequired";
            return;
        }

        if (EditHex && !HexFormatter.TryParse(EditData, out _))
        {
            EditError = "Terminal.Error.HexInvalid";
            return;
        }

        _store.Set(_editing, new PredefinedCommand(EditName.Trim(), EditData, EditHex));
        IsEditing = false;
    }

    [RelayCommand]
    private void CancelEdit() => IsEditing = false;

    public void Dispose()
    {
        _store.Changed -= _reload;
        Translator.Instance.LanguageChanged -= _reload;
    }
}
