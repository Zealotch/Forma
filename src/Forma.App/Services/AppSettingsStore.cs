using System.IO;
using System.Text.Json;
using Forma.Core.Presets;

namespace Forma.App.Services;

public sealed record AppSettings(
    bool AutoCloseAfterContextMenu = true,
    int AutoCloseDelayMs = 1500,
    string ContextMenuPosition = "Default");

public sealed class AppSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public string FilePath { get; }

    public AppSettingsStore(string? filePath = null)
    {
        FilePath = string.IsNullOrWhiteSpace(filePath)
            ? GetDefaultFilePath()
            : filePath;
    }

    public static string GetDefaultFilePath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Forma",
            "settings.json");

    public static string NormalizeContextMenuPosition(string? position)
    {
        var trimmed = position?.Trim();
        if (string.Equals(trimmed, "Top", StringComparison.OrdinalIgnoreCase))
        {
            return "Top";
        }

        if (string.Equals(trimmed, "Bottom", StringComparison.OrdinalIgnoreCase))
        {
            return "Bottom";
        }

        return "Default";
    }

    public AppSettings Load()
    {
        if (!File.Exists(FilePath))
        {
            return new AppSettings();
        }

        try
        {
            var json = File.ReadAllText(FilePath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (loaded is null)
            {
                return new AppSettings();
            }

            return Sanitize(loaded);
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var safeSettings = Sanitize(settings);
        var tempPath = OutputPathResolver.GetTempPath(FilePath);

        try
        {
            var json = JsonSerializer.Serialize(safeSettings, JsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, FilePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { }
            }
        }
    }

    private static AppSettings Sanitize(AppSettings settings) =>
        settings with
        {
            AutoCloseDelayMs = Math.Clamp(settings.AutoCloseDelayMs, 0, 30000),
            ContextMenuPosition = NormalizeContextMenuPosition(settings.ContextMenuPosition)
        };
}
