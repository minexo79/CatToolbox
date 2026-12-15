using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Infrastructure.Apify;

/// <summary>
/// Careful file IO for the Apify data:
///   read  - a file that cannot be parsed is copied to "&lt;name&gt;.corrupt-&lt;time&gt;" before it may be replaced;
///           a file that could neither be read nor copied must not be overwritten (<c>canWrite</c> = false).
///   write - temp file, then atomic replace. A failed write is logged, not thrown.
/// 讀不懂的檔案先另存壞檔；連另存都不行就不覆蓋。
/// </summary>
internal static class JsonFile
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static T? Read<T>(string path, TimeProvider clock, ILogger logger, out bool canWrite) where T : class
    {
        canWrite = true;
        if (!File.Exists(path))
            return null;
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options)
                ?? throw new JsonException("The file holds no data.");
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            var copy = $"{path}.corrupt-{clock.GetUtcNow():yyyyMMddHHmmss}";
            try
            {
                File.Copy(path, copy, overwrite: true);
                logger.LogWarning(ex, "{Path} was unreadable; a copy was kept at {Copy}", path, copy);
            }
            catch (Exception copyError) when (copyError is IOException or UnauthorizedAccessException)
            {
                canWrite = false;
                logger.LogWarning(copyError, "{Path} could not be read or copied; it will not be overwritten", path);
            }
            return null;
        }
    }

    public static bool Write<T>(string path, T value, ILogger logger) =>
        WriteText(path, JsonSerializer.Serialize(value, Options), logger);

    public static bool WriteText(string path, string content, ILogger logger)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".tmp", content);
            File.Move(path + ".tmp", path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "{Path} could not be written", path);
            return false;
        }
    }
}
