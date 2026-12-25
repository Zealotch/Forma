using Forma.Core.Models;

namespace Forma.Core.Engines;

/// <summary>Kontrak mesin konversi file.</summary>
public interface IConversionEngine
{
    EngineType EngineType { get; }

    Task<ConversionResult> ConvertAsync(
        string inputPath,
        ConversionPreset preset,
        string outputPath,
        IProgress<double>? progress,
        CancellationToken ct);
}
