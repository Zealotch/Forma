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
            return ConversionResult.Failed(inputPath, $"Input file not found: {inputPath}", sw.Elapsed);
        }

        if (!TryResolveFormat(preset.OutputExtension, out var format))
        {
            return ConversionResult.Failed(inputPath, $"Unsupported image output format: {preset.OutputExtension}", sw.Elapsed);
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

                PrepareImage(image, preset);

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

    /// <summary>Menggabungkan beberapa gambar menjadi satu dokumen (misal multi-halaman PDF) secara atomik.</summary>
    public async Task<ConversionResult> ConvertMergedAsync(
        IReadOnlyList<string> inputPaths,
        ConversionPreset preset,
        string outputPath,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();

        if (inputPaths.Count == 0)
        {
            return ConversionResult.Failed(string.Empty, "No input files provided for merge.", sw.Elapsed);
        }

        var primaryInput = inputPaths[0];
        foreach (var path in inputPaths)
        {
            if (!File.Exists(path))
            {
                return ConversionResult.Failed(primaryInput, $"Input file not found: {path}", sw.Elapsed);
            }
        }

        if (!TryResolveFormat(preset.OutputExtension, out var format))
        {
            return ConversionResult.Failed(primaryInput, $"Unsupported output format: {preset.OutputExtension}", sw.Elapsed);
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
                progress?.Report(5.0);

                using var collection = new MagickImageCollection();
                for (var i = 0; i < inputPaths.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();

                    var image = new MagickImage(inputPaths[i]);
                    try
                    {
                        PrepareImage(image, preset);
                        collection.Add(image);
                    }
                    catch
                    {
                        image.Dispose();
                        throw;
                    }

                    progress?.Report(5.0 + (((i + 1) / (double)inputPaths.Count) * 75.0));
                }

                ct.ThrowIfCancellationRequested();
                collection.Write(tempPath, format);
                ct.ThrowIfCancellationRequested();

                File.Move(tempPath, outputPath, overwrite: true);
                progress?.Report(100.0);
            }, ct).ConfigureAwait(false);

            sw.Stop();
            return ConversionResult.Succeeded(primaryInput, outputPath, sw.Elapsed);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            sw.Stop();
            return ConversionResult.Failed(primaryInput, ex.Message, sw.Elapsed, outputPath);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { }
            }
        }
    }

    private static void PrepareImage(MagickImage image, ConversionPreset preset)
    {
        image.AutoOrient();

        if (preset.RotateDegrees is int degrees && degrees % 360 != 0)
        {
            image.Rotate(degrees);
        }

        if (preset.ScalePercent is int scale && scale > 0 && scale != 100)
        {
            var clampedScale = Math.Clamp(scale, 1, 1000);
            var targetWidth = Math.Max(1u, (uint)Math.Round(image.Width * (clampedScale / 100.0)));
            var targetHeight = Math.Max(1u, (uint)Math.Round(image.Height * (clampedScale / 100.0)));
            image.Resize(new MagickGeometry(targetWidth, targetHeight) { IgnoreAspectRatio = false });
        }

        var ext = preset.OutputExtension.Trim().TrimStart('.').ToLowerInvariant();
        if (ext is "jpg" or "jpeg" or "bmp" or "pdf")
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
            case "pdf":
                format = MagickFormat.Pdf;
                return true;
            default:
                return Enum.TryParse(ext, ignoreCase: true, out format) && format != MagickFormat.Unknown;
        }
    }
}
