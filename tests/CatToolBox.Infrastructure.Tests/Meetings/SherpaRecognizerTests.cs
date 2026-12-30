using CatToolBox.Core.Abstractions;
using CatToolBox.Infrastructure.Meetings;
using NSubstitute;

namespace CatToolBox.Infrastructure.Tests.Meetings;

public sealed class SherpaRecognizerTests
{
    // The native library reports a broken model only on stderr; unchecked, the first use of it ends the process.
    [Fact]
    public void A_model_that_cannot_load_is_an_error()
    {
        var settings = Substitute.For<ISettingsService>();
        settings.Current.Returns(new AppSettings());
        var folder = Directory.CreateTempSubdirectory("模型").FullName;
        var before = Environment.CurrentDirectory;
        try
        {
            Assert.Throws<InvalidDataException>(() => new SherpaRecognizerFactory(settings).Create(folder));

            // Empty files make the native library end the process, so they must not reach it.
            foreach (var name in new[] { "encoder.int8.onnx", "decoder.onnx", "joiner.int8.onnx", "tokens.txt" })
                File.WriteAllText(Path.Combine(folder, name), "");
            Assert.Throws<InvalidDataException>(() => new SherpaRecognizerFactory(settings).Create(folder));
            Assert.Equal(before, Environment.CurrentDirectory);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
