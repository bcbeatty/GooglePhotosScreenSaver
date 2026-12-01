using System.Text.Json;
using System.Text.Json.Serialization;

namespace PhotoWallpaper.Core.Settings;

/// <summary>Reads and writes a JSON file atomically (write to temp, then replace).</summary>
public static class JsonFileStore
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public static T LoadOrDefault<T>(string path, Func<T> createDefault)
    {
        try
        {
            if (!File.Exists(path)) return createDefault();
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize<T>(stream, Options) ?? createDefault();
        }
        catch (JsonException)
        {
            // A corrupt file should not stop the app from starting.
            return createDefault();
        }
        catch (IOException)
        {
            // The other app is writing the file at this moment; try once more shortly after.
            Thread.Sleep(200);
            try
            {
                using var stream = File.OpenRead(path);
                return JsonSerializer.Deserialize<T>(stream, Options) ?? createDefault();
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                return createDefault();
            }
        }
    }

    public static void Save<T>(string path, T value)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = File.Create(temp))
            {
                JsonSerializer.Serialize(stream, value, Options);
            }

            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
