using CatToolBox.App.Apify;
using CatToolBox.App.Logging;
using CatToolBox.App.ViewModels;
using CatToolBox.TestSupport;
using Serilog;

namespace CatToolBox.App.Tests;

public sealed class LogTests : IDisposable
{
    private readonly TempRoot _root = new();
    private readonly LogFeed _feed = new();
    private readonly Serilog.Core.Logger _logger;
    private readonly List<string> _folders = [];

    public LogTests() => _logger = new LoggerConfiguration().WriteTo.Sink(_feed).CreateLogger();

    public void Dispose()
    {
        _logger.Dispose();
        _root.Dispose();
    }

    private sealed class RecordingFolders(List<string> folders) : IFolderOpener
    {
        public void Open(string folder) => folders.Add(folder);
    }

    private LogViewModel Vm() => new(_feed, new ImmediateDispatcher(), new RecordingFolders(_folders), _root.Paths,
        new CatToolBox.App.ViewModels.Riserbot.TrafficViewModel(new CatToolBox.Riserbot.TrafficFeed(), new ImmediateDispatcher()));

    [Fact]
    public void Log_page_shows_earlier_and_new_lines_of_the_whole_app_newest_first()
    {
        _logger.Information("CatToolBox started");
        var sut = Vm();

        _logger.Information("{Activity}", "Checked 1 run");

        Assert.Equal(2, sut.Lines.Count);
        Assert.EndsWith("] Checked 1 run", sut.Lines[0]);   // no quotes around the text
        Assert.EndsWith("] CatToolBox started", sut.Lines[1]);
    }

    [Fact]
    public void Log_keeps_500_lines()
    {
        var sut = Vm();

        for (var i = 0; i <= 500; i++)
            _logger.Information("line {Number}", i);

        Assert.Equal(500, sut.Lines.Count);
        Assert.EndsWith("line 500", sut.Lines[0]);
        Assert.Equal(500, Vm().Lines.Count);
    }

    [Fact]
    public void Log_marks_errors_and_names_the_exception()
    {
        _logger.Error(new InvalidOperationException("boom"), "Unhandled UI exception");

        var line = Assert.Single(Vm().Lines);
        Assert.Contains("[ERR] Unhandled UI exception", line);
        Assert.Contains("InvalidOperationException: boom", line);
    }

    [Fact]
    public void Log_folder_button_opens_the_log_folder()
    {
        Vm().OpenFolderCommand.Execute(null);

        Assert.Equal([_root.Paths.LogDirectory], _folders);
    }
}
