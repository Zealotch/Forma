namespace Forma.Core.Models;

/// <summary>Hasil akhir proses konversi satu file.</summary>
public sealed record ConversionResult
{
    public required bool Success { get; init; }
    public required string InputPath { get; init; }
    public string? OutputPath { get; init; }
    public string? ErrorMessage { get; init; }
    public TimeSpan Elapsed { get; init; }

    public static ConversionResult Succeeded(string inputPath, string outputPath, TimeSpan elapsed) =>
        new()
        {
            Success = true,
            InputPath = inputPath,
            OutputPath = outputPath,
            Elapsed = elapsed
        };

    public static ConversionResult Failed(string inputPath, string errorMessage, TimeSpan elapsed, string? outputPath = null) =>
        new()
        {
            Success = false,
            InputPath = inputPath,
            OutputPath = outputPath,
            ErrorMessage = errorMessage,
            Elapsed = elapsed
        };
}
