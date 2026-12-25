using System.Text.Json;
using System.Text.Json.Serialization;
using Forma.Core.Models;

namespace Forma.Core.Presets;

/// <summary>Menyimpan dan memuat daftar preset dari JSON lokal.</summary>
public sealed class PresetStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public string FilePath { get; }

    public PresetStore(string? filePath = null)
    {
        FilePath = string.IsNullOrWhiteSpace(filePath)
            ? GetDefaultFilePath()
            : filePath;
    }

    public static string GetDefaultFilePath() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Forma",
            "presets.json");

    /// <summary>Memuat preset dari disk, atau membuat dari bawaan jika belum ada.</summary>
    public async Task<IReadOnlyList<ConversionPreset>> LoadAsync(CancellationToken ct = default)
    {
        if (!File.Exists(FilePath))
        {
            var defaults = DefaultPresets.CreateDefault();
            await SaveAsync(defaults, ct).ConfigureAwait(false);
            return defaults;
        }

        await using var stream = File.OpenRead(FilePath);
        var loaded = await JsonSerializer.DeserializeAsync<List<ConversionPreset>>(stream, JsonOptions, ct)
            .ConfigureAwait(false);

        return loaded ?? [];
    }

    /// <summary>Menyimpan daftar preset secara atomik ke file JSON.</summary>
    public async Task SaveAsync(IReadOnlyList<ConversionPreset> presets, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presets);

        var dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tempPath = OutputPathResolver.GetTempPath(FilePath);
        try
        {
            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, presets, JsonOptions, ct).ConfigureAwait(false);
            }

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
}
