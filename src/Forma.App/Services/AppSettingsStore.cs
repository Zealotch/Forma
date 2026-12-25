using System.IO;
using System.Text.Json;
using Forma.Core.Models;
using Forma.Core.Presets;

namespace Forma.App.Services;

public sealed record AppSettings
{
    public bool AutoCloseAfterContextMenu { get; init; } = true;
    public int AutoCloseDelayMs { get; init; } = 1500;
    public string ContextMenuPosition { get; init; } = "Default";
    public int MaxSimultaneousConversions { get; init; } = AppSettingsStore.DefaultMaxSimultaneousConversions;
    public string VideoHardwareAcceleration { get; init; } = "Cpu";
    public bool CopyResultToClipboard { get; init; }
    public bool MoveOriginalToRecycleBin { get; init; }
}

public sealed class AppSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static int MaxProcessorCount => Math.Max(1, Environment.ProcessorCount);
    public static int DefaultMaxSimultaneousConversions => Math.Max(1, Environment.ProcessorCount / 2);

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

    public static string NormalizeVideoHardwareAcceleration(string? mode)
    {
        var trimmed = mode?.Trim();
        if (string.Equals(trimmed, "Nvenc", StringComparison.OrdinalIgnoreCase))
        {
            return "Nvenc";
        }

        if (string.Equals(trimmed, "Qsv", StringComparison.OrdinalIgnoreCase))
        {
            return "Qsv";
        }

        return "Cpu";
    }

    public static VideoAccelerationMode ParseVideoAccelerationMode(string? mode) =>
        NormalizeVideoHardwareAcceleration(mode) switch
        {
            "Nvenc" => VideoAccelerationMode.Nvenc,
            "Qsv" => VideoAccelerationMode.Qsv,
            _ => VideoAccelerationMode.Cpu
        };

    public AppSettings Load()
    {
        if (!File.Exists(FilePath))
        {
            return Sanitize(new AppSettings());
        }

        try
        {
            var json = File.ReadAllText(FilePath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (loaded is null)
            {
                return Sanitize(new AppSettings());
            }

            return Sanitize(loaded);
        }
        catch
        {
            return Sanitize(new AppSettings());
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

    private static AppSettings Sanitize(AppSettings settings)
    {
        var concurrency = settings.MaxSimultaneousConversions <= 0
            ? DefaultMaxSimultaneousConversions
            : Math.Clamp(settings.MaxSimultaneousConversions, 1, MaxProcessorCount);

        return settings with
        {
            AutoCloseDelayMs = Math.Clamp(settings.AutoCloseDelayMs, 0, 30000),
            ContextMenuPosition = NormalizeContextMenuPosition(settings.ContextMenuPosition),
            MaxSimultaneousConversions = concurrency,
            VideoHardwareAcceleration = NormalizeVideoHardwareAcceleration(settings.VideoHardwareAcceleration)
        };
    }
}
