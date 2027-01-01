namespace CatToolBox.App.Tests.Ui;

public sealed class NoAdonisTests
{
    [Fact]
    public void App_does_not_reference_AdonisUI() =>
        Assert.DoesNotContain(typeof(MainWindow).Assembly.GetReferencedAssemblies(), a => a.Name!.StartsWith("AdonisUI"));
}
