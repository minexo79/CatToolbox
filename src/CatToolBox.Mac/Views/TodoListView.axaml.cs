using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.ViewModels;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;

namespace CatToolBox.Mac.Views;

/// <summary>Shows the todo list in the selected layout, with its quick-add and edit panels.</summary>
public partial class TodoListView : UserControl
{
    private static readonly IBrush Urgent = Brush.Parse("#E5534B");
    private static readonly IBrush High = Brush.Parse("#F0A030");
    private static readonly IBrush Normal = Brush.Parse("#5B8DEF");
    private static readonly IBrush Low = Brush.Parse("#7D8590");

    /// <summary>Gets the priority badge's colour.</summary>
    public static IValueConverter PriorityBrush { get; } = new FuncValueConverter<Priority, IBrush>(priority => priority switch
    {
        Priority.Urgent => Urgent,
        Priority.High => High,
        Priority.Normal => Normal,
        _ => Low,
    });

    /// <summary>Gets the observable option whose label follows language changes.</summary>
    public static IValueConverter PriorityOption { get; } = new FuncValueConverter<Priority, Option<Priority>>(
        priority => Choices.Priorities.First(p => p.Value == priority));

    /// <summary>Gets the completion marker for the card title or table row.</summary>
    public static IValueConverter IsDone { get; } = new FuncValueConverter<TodoStatus, bool>(status => status == TodoStatus.Done);

    /// <summary>Gets the date chip in the local calendar, even when storage uses a different offset.</summary>
    public static IValueConverter ShortDate { get; } = new FuncValueConverter<DateTimeOffset?, string>(
        date => date is { } d ? $"#{d.LocalDateTime:MM/dd}" : "");

    /// <summary>Initializes a new instance of the <see cref="TodoListView"/> class.</summary>
    public TodoListView() => InitializeComponent();

    private void OnAddTitleKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Return && DataContext is TodoListViewModel vm && vm.QuickAdd.AddCommand.CanExecute(null))
        {
            vm.QuickAdd.AddCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnCancelEdit(object? sender, RoutedEventArgs e)
    {
        // Clear the selection too, so clicking the same row can open it again.
        var vm = (TodoListViewModel)DataContext!;
        vm.Editor.CancelCommand.Execute(null);
        TodoRows.SelectedItem = null;
    }

    private void OnRowContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (sender is not Control { DataContext: TodoItem item } row || DataContext is not TodoListViewModel vm)
            return;

        // Capture the clicked row, not the selected one. Read catalogs only on demand so edits are reflected
        // on the next open without keeping a copy of every choice on each realized row.
        var tr = Translator.Instance;
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = tr.Get("Todos.ToggleDoneTip"), Command = vm.ToggleDoneCommand, CommandParameter = item });
        menu.Items.Add(new Separator());
        menu.Items.Add(ChoiceMenu("Field.Priority", Choices.Priorities, p => p.Name, p => vm.SetPriorityAsync(item, p.Value)));
        menu.Items.Add(ChoiceMenu("Field.Category", vm.Catalog.Options, c => c.Name, c => vm.SetCategoryAsync(item, c.Id)));
        menu.Items.Add(ChoiceMenu("Field.MessageSource", vm.Sources.Options, s => s.Name, s => vm.SetSourceAsync(item, s.Id)));
        menu.Items.Add(new Separator());
        menu.Items.Add(item.IsDeleted
            ? new MenuItem { Header = tr.Get("Common.Restore"), Command = vm.RestoreCommand, CommandParameter = item }
            : new MenuItem { Header = tr.Get("Common.Delete"), Command = vm.DeleteCommand, CommandParameter = item });
        menu.Open(row);
        e.Handled = true;
    }

    private static MenuItem ChoiceMenu<T>(string key, IEnumerable<T> options, Func<T, string> label, Func<T, Task> apply)
    {
        var menu = new MenuItem { Header = Translator.Instance.Get(key) };
        foreach (var option in options)
        {
            var choice = new MenuItem { Header = label(option) };
            choice.Click += async (_, _) => await apply(option);
            menu.Items.Add(choice);
        }
        return menu;
    }
}
