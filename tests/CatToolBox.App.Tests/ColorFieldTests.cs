using System.Windows.Media;
using CatToolBox.App.Controls;

namespace CatToolBox.App.Tests;

public sealed class ColorFieldTests
{
    private static void RunSta(Action body)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { body(); } catch (Exception e) { error = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }

    [Fact]
    public void TC_APP_COLOR_FIELD_01_Swatch_follows_Hex_when_it_changes()
    {
        RunSta(() =>
        {
            var field = new ColorField { Hex = "#57AB5A" };
            var first = ((SolidColorBrush)field.SwatchControl.Fill).Color;
            field.Hex = "#E5534B";
            var second = ((SolidColorBrush)field.SwatchControl.Fill).Color;

            Assert.Equal(System.Windows.Media.Color.FromRgb(0x57, 0xAB, 0x5A), first);
            Assert.Equal(System.Windows.Media.Color.FromRgb(0xE5, 0x53, 0x4B), second);
        });
    }
}

