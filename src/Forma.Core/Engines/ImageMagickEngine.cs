using System.Diagnostics;
using Forma.Core.Models;
using Forma.Core.Presets;
using ImageMagick;

namespace Forma.Core.Engines;

/// <summary>Mesin konversi gambar berbasis Magick.NET dengan penulisan atomik.</summary>
public sealed class ImageMagickEngine : IConversionEngine
{
    public EngineType EngineType => EngineType.ImageMagick;

    public async Task<ConversionResult> ConvertAsync(
        string inputPath,
        ConversionPreset preset,
        string outputPath,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();

        if (!File.Exists(inputPath))
        {
            return ConversionResult.Failed(inputPath, $"File input tidak ditemukan: {inputPath}", sw.Elapsed);
        }

        if (!TryResolveFormat(preset.OutputExtension, out var format))
        {
            return ConversionResult.Failed(inputPath, $"Format output gambar tidak didukung: {preset.OutputExtension}", sw.Elapsed);
        }

        var outputDir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        var tempPath = OutputPathResolver.GetTempPath(outputPath);

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report(10.0);

                using var image = new MagickImage(inputPath);
                ct.ThrowIfCancellationRequested();

                image.AutoOrient();

                var ext = preset.OutputExtension.Trim().TrimStart('.').ToLowerInvariant();
                if (ext is "jpg" or "jpeg" or "bmp")
                {
                    image.BackgroundColor = MagickColors.White;
                    image.Alpha(AlphaAction.Remove);
                }

                if (ext == "ico" && (image.Width > 256 || image.Height > 256))
                {
                    image.Resize(new MagickGeometry(256, 256) { Greater = true });
                }

                if (preset.Quality.HasValue)
                {
                    image.Quality = (uint)Math.Clamp(preset.Quality.Value, 1, 100);
                }

                ct.ThrowIfCancellationRequested();
                progress?.Report(60.0);

                image.Write(tempPath, format);
                ct.ThrowIfCancellationRequested();

                File.Move(tempPath, outputPath, overwrite: true);
                progress?.Report(100.0);
            }, ct).ConfigureAwait(false);

            sw.Stop();
            return ConversionResult.Succeeded(inputPath, outputPath, sw.Elapsed);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            sw.Stop();
            return ConversionResult.Failed(inputPath, ex.Message, sw.Elapsed, outputPath);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { }
            }
        }
    }

    private static bool TryResolveFormat(string outputExtension, out MagickFormat format)
    {
        var ext = outputExtension.Trim().TrimStart('.').ToLowerInvariant();
        switch (ext)
        {
            case "png":
                format = MagickFormat.Png;
                return true;
            case "jpg":
            case "jpeg":
                format = MagickFormat.Jpg;
                return true;
            case "webp":
                format = MagickFormat.WebP;
                return true;
            case "avif":
                format = MagickFormat.Avif;
                return true;
            case "ico":
                format = MagickFormat.Ico;
                return true;
            case "bmp":
                format = MagickFormat.Bmp;
                return true;
            case "tif":
            case "tiff":
                format = MagickFormat.Tiff;
                return true;
            case "gif":
                format = MagickFormat.Gif;
                return true;
            default:
                return Enum.TryParse(ext, ignoreCase: true, out format) && format != MagickFormat.Unknown;
        }
    }
}
