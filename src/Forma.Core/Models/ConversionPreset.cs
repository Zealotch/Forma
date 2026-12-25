namespace Forma.Core.Models;

/// <summary>Definisi preset konversi file.</summary>
public sealed record ConversionPreset
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? SubMenu { get; init; }
    public required string[] InputExtensions { get; init; }
    public required string OutputExtension { get; init; }
    public required EngineType Engine { get; init; }
    public int? Quality { get; init; }
    public string? ExtraArgs { get; init; }
    public bool MergeInputs { get; init; }
    public int? ScalePercent { get; init; }
    public int? RotateDegrees { get; init; }

    /// <summary>Memeriksa apakah ekstensi file didukung preset ini.</summary>
    public bool SupportsExtension(string extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return false;
        }

        var normalized = extension.Trim().TrimStart('.').ToLowerInvariant();
        return InputExtensions.Contains(normalized, StringComparer.OrdinalIgnoreCase);
    }
}
