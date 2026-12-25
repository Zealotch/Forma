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

    /// <summary>Memuat preset dari disk, membuat dari bawaan jika belum ada, dan menambahkan preset bawaan baru yang belum terdaftar.</summary>
    public async Task<IReadOnlyList<ConversionPreset>> LoadAsync(CancellationToken ct = default)
    {
        if (!File.Exists(FilePath))
        {
            var defaults = DefaultPresets.CreateDefault();
            await SaveAsync(defaults, ct).ConfigureAwait(false);
            return defaults;
        }

        List<ConversionPreset>? loaded;
        await using (var stream = File.OpenRead(FilePath))
        {
            loaded = await JsonSerializer.DeserializeAsync<List<ConversionPreset>>(stream, JsonOptions, ct)
                .ConfigureAwait(false);
        }

        var presets = loaded ?? [];
        var existingIds = new HashSet<string>(
            presets.Select(p => p.Id),
            StringComparer.OrdinalIgnoreCase);

        var addedMissingDefault = false;
        foreach (var defaultPreset in DefaultPresets.CreateDefault())
        {
            if (existingIds.Add(defaultPreset.Id))
            {
                presets.Add(defaultPreset);
                addedMissingDefault = true;
            }
        }

        if (addedMissingDefault)
        {
            await SaveAsync(presets, ct).ConfigureAwait(false);
        }

        return presets;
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
