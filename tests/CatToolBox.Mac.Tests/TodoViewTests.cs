using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.ViewModels;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Enums;
using CatToolBox.Mac.Views;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace CatToolBox.Mac.Tests;

/// <summary>Exercises the todo page through the real shell, including its bindings and persistence.</summary>
public sealed class TodoViewTests
{
    [AvaloniaFact]
    public async Task Enter_adds_a_dated_card_and_the_table_edits_the_same_todo()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var (window, main) = ShowTodos(app);
        var todos = main.Todos;
        Click(window, "AddButton");
        var title = Visible<TextBox>(window, "AddTitle");
        var date = new DateTime(2032, 10, 11);
        Visible<CalendarDatePicker>(window, "AddDueDate").SelectedDate = date;
        Visible<ComboBox>(window, "AddPriority").SelectedValue = Priority.High;
        title.Focus();
        window.KeyTextInput("Call the vet");
        Press(window, PhysicalKey.Enter);
        await FinishAsync(todos.QuickAdd.AddCommand.ExecutionTask!, todos);

        var row = Assert.Single(todos.Items);
        Assert.Equal(date, row.DueDate?.LocalDateTime);
        Assert.Equal(Priority.High, row.Priority);
        Assert.Contains("Call the vet", Labels(window));
        Assert.Contains("#" + Translator.Instance.Get("Priority.High"), Labels(window));
        Assert.DoesNotContain(Translator.Instance.Get("Field.Title"), Labels(window));

        main.Settings.TodoLayout = TodoLayout.Table;
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(Translator.Instance.Get("Field.Title"), Labels(window));
        Assert.Contains("Call the vet", Labels(window));
        Visible<ListBox>(window, "TodoRows").SelectedItem = row;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(date, Visible<CalendarDatePicker>(window, "EditDueDate").SelectedDate);
        Visible<TextBox>(window, "EditTitle").Text = "Call the clinic";
        Click(window, "SaveEdit");
        await FinishAsync(todos.Editor.SaveCommand.ExecutionTask!, todos);
        Assert.Contains("Call the clinic", Labels(window));
        Assert.DoesNotContain("Call the vet", Labels(window));
        Assert.True(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages.Distinct()));
    }

    [AvaloniaFact]
    public async Task Trash_filter_exposes_restore_and_restored_todos_return_to_open()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var (window, main) = ShowTodos(app);
        var todos = main.Todos;
        todos.QuickAdd.Title = "Buy treats";
        await FinishAsync(todos.QuickAdd.AddCommand.ExecuteAsync(null), todos);
        Click(window, "DeleteTodo");
        await FinishAsync(todos.DeleteCommand.ExecutionTask!, todos);
        Assert.DoesNotContain("Buy treats", Labels(window));
        Visible<ComboBox>(window, "ViewFilter").SelectedValue = TodoView.Trash;
        await FinishAsync(todos.WhenIdle, todos);
        Assert.Contains("Buy treats", Labels(window));
        Click(window, "RestoreTodo");
        await FinishAsync(todos.RestoreCommand.ExecutionTask!, todos);
        Assert.DoesNotContain("Buy treats", Labels(window));
        Visible<ComboBox>(window, "ViewFilter").SelectedValue = TodoView.Open;
        await FinishAsync(todos.WhenIdle, todos);
        Assert.Contains("Buy treats", Labels(window));
        Assert.True(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages.Distinct()));
    }

    [AvaloniaFact]
    public async Task Changing_a_category_through_the_row_menu_updates_the_chip_and_filter()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var (window, main) = ShowTodos(app);
        var todos = main.Todos;
        todos.QuickAdd.Title = "Book appointment";
        await FinishAsync(todos.QuickAdd.AddCommand.ExecuteAsync(null), todos);
        var title = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Book appointment");
        var point = title.TranslatePoint(new Point(4, 4), window)!.Value;
        window.MouseDown(point, MouseButton.Right);
        window.MouseUp(point, MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
        var menu = Assert.IsType<ContextMenu>(Assert.Single(window.OpenedPopups).Child);
        var categories = menu.Items.OfType<MenuItem>().Single(i => Equals(i.Header, Translator.Instance.Get("Field.Category")));
        var category = main.Categories.Catalog.Items.First();
        var choice = categories.Items.OfType<MenuItem>().Single(i => Equals(i.Header, category.Name));
        // The menu action itself is asynchronous; wait for the resulting change before awaiting its reload.
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var messenger = app.Services.GetRequiredService<IMessenger>();
        messenger.Register<TaskCompletionSource, TodoChanged>(changed, static (recipient, _) => recipient.TrySetResult());
        choice.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await FinishAsync(changed.Task.WaitAsync(TimeSpan.FromSeconds(3)), todos);
        messenger.Unregister<TodoChanged>(changed);
        Assert.Contains("#" + category.Name, Labels(window));

        var filter = Visible<ComboBox>(window, "CategoryFilter");
        filter.SelectedItem = todos.CategoryFilters.Single(c => c.Uncategorized);
        await FinishAsync(todos.WhenIdle, todos);
        Assert.DoesNotContain("Book appointment", Labels(window));
        filter.SelectedItem = todos.CategoryFilters.Single(c => c.Id == category.Id);
        await FinishAsync(todos.WhenIdle, todos);
        Assert.Contains("Book appointment", Labels(window));
        Assert.True(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages.Distinct()));
    }

    [AvaloniaFact]
    public async Task Classification_validates_category_colour_and_shows_both_catalogs()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var (window, main) = ShowTodos(app);
        var tabs = Visible<TabControl>(window, "TodoTabs");
        tabs.SelectedIndex = TodoPageViewModel.ClassificationTab;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(TodoPageViewModel.ClassificationTab, main.TodoPage.SelectedTab);
        Assert.Contains("LINE", Labels(window));
        Click(window, "AddCategory");
        var dialog = Assert.Single(window.OwnedWindows);
        Visible<TextBox>(dialog, "NameBox").Text = "Veterinary";
        Visible<TextBox>(dialog, "HexBox").Text = "#oops";
        Click(dialog, "SaveItem");
        await main.Categories.AddCommand.ExecutionTask!;
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(Translator.Instance.Get("Err.ColorInvalid"), Labels(dialog));
        var hex = Visible<TextBox>(dialog, "HexBox");
        hex.Text = "#1080FF";
        Click(dialog, "ColorButton");
        var flyout = Assert.IsType<Flyout>(Visible<Button>(dialog, "ColorButton").Flyout);
        var picker = Assert.IsAssignableFrom<Control>(flyout.Content);
        var brightness = picker.GetVisualDescendants().OfType<Slider>().Single();
        brightness.Value = 0;
        Assert.Equal("#000000", hex.Text);
        brightness.Value = 1;
        Assert.Equal("#1080FF", hex.Text);
        flyout.Hide();
        Dispatcher.UIThread.RunJobs();
        Click(dialog, "SaveItem");
        await main.Categories.AddCommand.ExecutionTask!;
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(window.OwnedWindows);
        var category = main.Categories.Catalog.Items.Single(c => c.Name == "Veterinary");
        Assert.Equal("#1080FF", category.ColorHex);
        var categories = window.GetVisualDescendants().OfType<ListBox>().Single(list => list.Items.Contains(category));
        categories.ScrollIntoView(category);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Veterinary", Labels(window));
        main.TodoPage.SelectedTab = TodoPageViewModel.ListTab;
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(Visible<ComboBox>(window, "CategoryFilter").Items.OfType<CategoryFilterOption>(), c => c.Name == "Veterinary");
        Assert.True(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages.Distinct()));
    }

    [AvaloniaFact]
    public async Task New_message_source_can_be_selected_and_cleared_in_the_editor()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var (window, main) = ShowTodos(app);
        var todos = main.Todos;
        main.TodoPage.SelectedTab = TodoPageViewModel.ClassificationTab;
        Dispatcher.UIThread.RunJobs();
        Click(window, "AddSource");
        var dialog = Assert.Single(window.OwnedWindows);
        Assert.DoesNotContain(Translator.Instance.Get("Cat.ColorTitle"), Labels(dialog));
        var name = Visible<TextBox>(dialog, "NameBox");
        name.Focus();
        dialog.KeyTextInput("Clinic voicemail");
        // Enter activates the default button on key-down, closing the modal before key-up.
        dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await main.Sources.AddCommand.ExecutionTask!;
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(window.OwnedWindows);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);

        main.TodoPage.SelectedTab = TodoPageViewModel.ListTab;
        Dispatcher.UIThread.RunJobs();
        Click(window, "AddButton");
        var sources = window.GetVisualDescendants().OfType<ComboBox>()
            .Single(c => c.IsEffectivelyVisible && c.Items.OfType<SourceOption>().Any());
        var voicemail = sources.Items.OfType<SourceOption>().Single(s => s.Name == "Clinic voicemail");
        sources.SelectedItem = voicemail;
        var title = Visible<TextBox>(window, "AddTitle");
        title.Focus();
        window.KeyTextInput("Return call");
        Press(window, PhysicalKey.Enter);
        await FinishAsync(todos.QuickAdd.AddCommand.ExecutionTask!, todos);
        var row = Assert.Single(todos.Items);
        Assert.Equal(voicemail.Id, row.MessageSourceId);

        Visible<ListBox>(window, "TodoRows").SelectedItem = row;
        Dispatcher.UIThread.RunJobs();
        var editorSources = window.GetVisualDescendants().OfType<ComboBox>()
            .Single(c => c.IsEffectivelyVisible && c.Items.OfType<SourceOption>().Any());
        Assert.Equal(voicemail.Id, editorSources.SelectedValue);
        editorSources.SelectedItem = editorSources.Items.OfType<SourceOption>().Single(s => s.Id is null);
        Click(window, "SaveEdit");
        await FinishAsync(todos.Editor.SaveCommand.ExecutionTask!, todos);
        Assert.Null(Assert.Single(todos.Items).MessageSourceId);
        Assert.True(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages.Distinct()));
    }

    private static (MainWindow Window, MainViewModel Main) ShowTodos(MacShellHarness app)
    {
        var window = app.Services.GetRequiredService<MainWindow>();
        var main = app.Services.GetRequiredService<MainViewModel>();
        window.Show();
        main.CurrentPage = AppPage.Todos;
        Dispatcher.UIThread.RunJobs();
        return (window, main);
    }

    private static async Task FinishAsync(Task command, TodoListViewModel todos)
    {
        await command;
        Dispatcher.UIThread.RunJobs(); // the change notification queues a reload
        await todos.WhenIdle;
        Dispatcher.UIThread.RunJobs();
    }

    private static T Visible<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetVisualDescendants().OfType<T>(), c => c.IsEffectivelyVisible && c.Name == name);

    private static IEnumerable<string?> Labels(Window window) => window.GetVisualDescendants().OfType<TextBlock>()
        .Where(t => t.IsEffectivelyVisible).Select(t => t.Text);

    private static void Click(Window window, string name)
    {
        Assert.True(Visible<Button>(window, name).Focus());
        Press(window, PhysicalKey.Space);
    }

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }
}
