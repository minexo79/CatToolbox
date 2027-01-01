using CatToolBox.UI.Controls;
using CatToolBox.App.Controls;

namespace CatToolBox.App.Tests;

public sealed class NumberBoxTests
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

    [Theory]
    [InlineData("15", 15)]
    [InlineData("1", 2)]              // below the minimum
    [InlineData("99999999999", 60)]   // above the maximum, and more than an int holds
    [InlineData("abc", 6)]            // not a number: the last value comes back
    [InlineData("", 6)]
    public void TC_APP_NUMBER_BOX_01_Commit_takes_clamps_or_restores_the_typed_text(string typed, int expected)
    {
        RunSta(() =>
        {
            var box = new NumberBox { Minimum = 2, Maximum = 60, Value = 6 };
            box.InputControl.Text = typed;

            Assert.Equal(6, box.Value);   // nothing happens while typing
            box.Commit();

            Assert.Equal(expected, box.Value);
            Assert.Equal(expected.ToString(), box.InputControl.Text);
        });
    }

    [Fact]
    public void TC_APP_NUMBER_BOX_02_Arrows_start_from_the_typed_text_and_stop_at_the_limits()
    {
        RunSta(() =>
        {
            var box = new NumberBox { Minimum = 2, Maximum = 60, Value = 6 };
            box.InputControl.Text = "59";
            box.StepBy(1);
            Assert.Equal(60, box.Value);
            box.StepBy(1);
            Assert.Equal(60, box.Value);

            box.Value = 2;
            box.StepBy(-1);
            Assert.Equal(2, box.Value);
            Assert.Equal("2", box.InputControl.Text);
        });
    }
}
