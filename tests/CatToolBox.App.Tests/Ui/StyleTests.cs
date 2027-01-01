using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using CatToolBox.UI;
using CatToolBox.UI.Controls;
using CatToolBox.UI.Theming;

namespace CatToolBox.App.Tests.Ui;

public sealed class StyleTests
{
    private static ResourceDictionary Styles() =>
        (ResourceDictionary)Application.LoadComponent(new Uri("/CatToolBox.UI;component/Themes/Controls.xaml", UriKind.Relative));

    [Theory]
    [InlineData("Ui.Button.Primary")]
    [InlineData("Ui.Button.Outline")]
    [InlineData("Ui.Button.Danger")]
    [InlineData("Ui.Button.Toolbar")]
    [InlineData("Ui.ToggleButton.Toolbar")]
    [InlineData("Ui.ToggleSwitch")]
    [InlineData("Ui.Card")]
    [InlineData("Ui.Badge")]
    [InlineData("Ui.Alert")]
    [InlineData("Ui.PivotTabControl")]
    [InlineData("Ui.ReadingTextBox")]
    public void Named_style_exists(string key) => Sta.Run(() => Assert.IsType<Style>(Styles()[key]));

    [Fact]
    public void Multi_line_boxes_start_at_the_top() => Sta.Run(() =>
    {
        var style = (Style)Styles()[typeof(TextBox)];
        var one = new TextBox { Style = style };
        var many = new TextBox { Style = style, AcceptsReturn = true };
        Assert.Equal(VerticalAlignment.Center, one.VerticalContentAlignment);
        Assert.Equal(VerticalAlignment.Top, many.VerticalContentAlignment);
    });

    [Fact]
    public void Implicit_styles_cover_used_controls() => Sta.Run(() =>
    {
        var styles = Styles();
        Type[] used =
        [
            typeof(Button), typeof(ToggleButton), typeof(RepeatButton), typeof(TextBlock), typeof(TextBox), typeof(PasswordBox),
            typeof(ComboBox), typeof(ComboBoxItem), typeof(CheckBox), typeof(RadioButton), typeof(ListBox), typeof(ListBoxItem),
            typeof(DataGrid), typeof(DataGridRow), typeof(DataGridCell), typeof(DataGridColumnHeader), typeof(TabControl),
            typeof(TabItem), typeof(ScrollViewer), typeof(ScrollBar), typeof(ContextMenu), typeof(MenuItem), typeof(Separator),
            typeof(ToolTip), typeof(ProgressBar), typeof(Slider), typeof(Expander), typeof(DatePicker), typeof(Calendar),
            typeof(CommandButton), typeof(SettingCard), typeof(SettingExpander),
        ];
        Assert.Empty(used.Where(type => styles[type] is not Style).Select(type => type.Name));
    });

    [Theory]
    [InlineData(UiTheme.Light)]
    [InlineData(UiTheme.Dark)]
    public void Every_styled_control_lays_out(UiTheme theme) => Sta.Run(() =>
    {
        var root = new StackPanel();
        root.Resources.MergedDictionaries.Add(ThemeManager.BuildPalette(theme, "blue"));
        root.Resources.MergedDictionaries.Add(Styles());
        var password = new PasswordBox();
        Watermark.SetText(password, "token");
        var combo = new ComboBox { ItemsSource = new[] { "a", "b" }, SelectedIndex = 0 };
        var tabs = new TabControl();
        tabs.Items.Add(new TabItem { Header = "one", Content = "body" });
        var grid = new DataGrid { ItemsSource = new[] { new { Name = "row" } }, Height = 80 };
        var menu = new Menu();
        var item = new MenuItem { Header = "menu" };
        item.Items.Add(new MenuItem { Header = "child" });
        item.Items.Add(new Separator());
        menu.Items.Add(item);
        var controls = new FrameworkElement[]
        {
            new Button { Content = "button" }, new ToggleButton { Content = "t" }, new TextBox(), password, combo,
            new ComboBox { IsEditable = true }, new CheckBox { Content = "c" }, new RadioButton { Content = "r" },
            new ListBox { ItemsSource = new[] { "x" } }, grid, tabs, menu, new ProgressBar { Value = 40, Height = 8 },
            new Slider(), new Expander { Header = "h", IsExpanded = true, Content = "c" }, new DatePicker(), new Calendar(),
            new CommandButton { Label = "cmd" }, new SettingCard { Title = "s" },
            new SettingExpander { Title = "e", IsExpanded = true }, new NumberBox(), new Spinner(),
        };
        foreach (var control in controls)
            root.Children.Add(control);

        root.Measure(new Size(600, 4000));
        root.Arrange(new Rect(0, 0, 600, 4000));
        root.UpdateLayout();

        Assert.All(controls, c => Assert.True(c.ActualHeight > 0, c.GetType().Name));
    });
}
