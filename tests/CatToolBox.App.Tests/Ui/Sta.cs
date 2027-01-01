using System.Runtime.CompilerServices;
using System.Windows.Controls;

namespace CatToolBox.App.Tests.Ui;

/// <summary>
/// The one way a test runs WPF code. WPF can deadlock when two threads load XAML for the first time at once: one holds
/// the parser's lock and waits for a control's static constructor, the other runs that constructor and waits for the
/// lock. The whole test run then stops. So STA bodies run one at a time, and the constructors seen in the deadlock run
/// before any test starts (a view model test can reach them without an STA thread).
/// </summary>
internal static class Sta
{
    private static readonly Lock Gate = new();

#pragma warning disable CA2255 // a module initializer is meant for applications; here it must precede every test
    [ModuleInitializer]
    internal static void PreventDeadlocks()
    {
        // A second deadlock: a graphics driver asks Windows for a known folder while it loads (it holds the loader lock),
        // and the first such call in the process loads a DLL of its own. Make that first call now, on one thread.
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        RuntimeHelpers.RunClassConstructor(typeof(ItemsControl).TypeHandle);
        RuntimeHelpers.RunClassConstructor(typeof(ContentPresenter).TypeHandle);
    }
#pragma warning restore CA2255

    public static void Run(Action body)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { body(); } catch (Exception e) { error = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        lock (Gate)
        {
            thread.Start();
            thread.Join();
        }

        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }
}
