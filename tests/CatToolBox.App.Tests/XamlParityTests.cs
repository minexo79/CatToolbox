using System.IO;
using System.Windows;
using System.Windows.Markup;
using CatToolBox.App.Localization;

namespace CatToolBox.App.Tests;

/// <summary>
/// Both shells read the UI texts through the framework-neutral <see cref="XamlStringDictionary"/>. On Windows the texts
/// were read by WPF's XAML reader before, so every text must come out exactly as WPF reads it (whitespace included).
/// </summary>
public sealed class XamlParityTests
{
    private static void OnSta(Action body)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { body(); } catch (Exception e) { error = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }

    [Theory]
    [InlineData("en")]
    [InlineData("zh-TW")]
    public void The_shared_loader_reads_every_text_as_wpf_does(string language) => OnSta(() =>
    {
        var file = Path.Combine(RepoRoot(), "src", "CatToolBox.App.Shared", "Localization", $"Strings.{language}.xaml");
        var wpf = (ResourceDictionary)XamlReader.Parse(File.ReadAllText(file));
        var expected = wpf.Keys.Cast<object>().Where(k => k is string && wpf[k] is string).ToDictionary(k => (string)k, k => (string)wpf[k]);

        var actual = XamlStringDictionary.Load(language);

        Assert.Equal(expected.Keys.Order(), actual.Keys.Order());
        foreach (var (key, text) in expected)
            Assert.True(text == actual[key], $"'{key}': WPF [{Visible(text)}] vs shared [{Visible(actual[key])}]");
    });

    private static string Visible(string text) => text.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CatToolBox.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("CatToolBox.slnx was not found above the test folder.");
    }
}
