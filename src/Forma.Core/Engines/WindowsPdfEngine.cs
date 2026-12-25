using System.Diagnostics;
using Forma.Core.Models;
using Forma.Core.Presets;
using Windows.Data.Pdf;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.UI;

namespace Forma.Core.Engines;

/// <summary>Mesin render PDF ke PNG/JPG berbasis native Windows.Data.Pdf tanpa dependensi Ghostscript.</summary>
public sealed class WindowsPdfEngine : IConversionEngine
{
    private const double RenderScale = 2.0;
    private const uint FlatPageThreshold = 5;
    private static readonly Lock DirectoryLock = new();

    public EngineType EngineType => EngineType.WindowsPdf;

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

        var ext = preset.OutputExtension.Trim().TrimStart('.').ToLowerInvariant();
        if (ext is not ("png" or "jpg" or "jpeg"))
        {
            return ConversionResult.Failed(inputPath, $"Unsupported PDF export format: {preset.OutputExtension}", sw.Elapsed);
        }

        var isJpeg = ext is "jpg" or "jpeg";
        var normalizedExt = isJpeg ? "jpg" : "png";

        try
        {
            ct.ThrowIfCancellationRequested();

            var fullInputPath = Path.GetFullPath(inputPath);
            var storageFile = await StorageFile.GetFileFromPathAsync(fullInputPath).AsTask(ct).ConfigureAwait(false);

            PdfDocument pdfDocument;
            try
            {
                pdfDocument = await PdfDocument.LoadFromFileAsync(storageFile).AsTask(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                sw.Stop();
                return ConversionResult.Failed(inputPath, "PDF is password-protected or corrupted.", sw.Elapsed);
            }

            if (pdfDocument.IsPasswordProtected)
            {
                sw.Stop();
                return ConversionResult.Failed(inputPath, "PDF is password-protected or corrupted.", sw.Elapsed);
            }

            if (pdfDocument.PageCount == 0)
            {
                sw.Stop();
                return ConversionResult.Failed(inputPath, "PDF document contains no pages.", sw.Elapsed);
            }

            if (pdfDocument.PageCount == 1)
            {
                var outputDir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrWhiteSpace(outputDir))
                {
                    Directory.CreateDirectory(outputDir);
                }

                ct.ThrowIfCancellationRequested();
                using var page = pdfDocument.GetPage(0);
                await RenderPageToFileAsync(page, outputPath, isJpeg, preset.Quality, ct).ConfigureAwait(false);
                progress?.Report(100.0);

                sw.Stop();
                return ConversionResult.Succeeded(inputPath, outputPath, sw.Elapsed);
            }

            if (pdfDocument.PageCount <= FlatPageThreshold)
            {
                var targetDir = Path.GetDirectoryName(outputPath)
                    ?? Path.GetDirectoryName(fullInputPath)
                    ?? Environment.CurrentDirectory;
                Directory.CreateDirectory(targetDir);

                var baseName = Path.GetFileNameWithoutExtension(inputPath);
                string? firstPagePath = null;

                for (uint i = 0; i < pdfDocument.PageCount; i++)
                {
                    ct.ThrowIfCancellationRequested();

                    var pageFilePath = ResolveUniqueFilePath(targetDir, $"{baseName}_{i + 1}", normalizedExt);
                    firstPagePath ??= pageFilePath;

                    using var page = pdfDocument.GetPage(i);
                    await RenderPageToFileAsync(page, pageFilePath, isJpeg, preset.Quality, ct).ConfigureAwait(false);

                    progress?.Report(((i + 1) / (double)pdfDocument.PageCount) * 100.0);
                }

                sw.Stop();
                return ConversionResult.Succeeded(inputPath, firstPagePath ?? outputPath, sw.Elapsed);
            }

            var parentDir = Path.GetDirectoryName(outputPath);
            string pagesDir;
            lock (DirectoryLock)
            {
                pagesDir = OutputPathResolver.ResolveOutputDirectory(inputPath, "_pages", parentDir);
                Directory.CreateDirectory(pagesDir);
            }

            var digits = Math.Max(3, pdfDocument.PageCount.ToString().Length);

            for (uint i = 0; i < pdfDocument.PageCount; i++)
            {
                ct.ThrowIfCancellationRequested();

                using var page = pdfDocument.GetPage(i);
                var pageFilePath = Path.Combine(pagesDir, $"page_{(i + 1).ToString($"D{digits}")}.{normalizedExt}");
                await RenderPageToFileAsync(page, pageFilePath, isJpeg, preset.Quality, ct).ConfigureAwait(false);

                progress?.Report(((i + 1) / (double)pdfDocument.PageCount) * 100.0);
            }

            sw.Stop();
            return ConversionResult.Succeeded(inputPath, pagesDir, sw.Elapsed);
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
    }

    private static async Task RenderPageToFileAsync(
        PdfPage page,
        string targetPath,
        bool isJpeg,
        int? quality,
        CancellationToken ct)
    {
        var tempPath = OutputPathResolver.GetTempPath(targetPath);

        try
        {
            var destWidth = Math.Max(1u, (uint)Math.Round(page.Size.Width * RenderScale));
            var destHeight = Math.Max(1u, (uint)Math.Round(page.Size.Height * RenderScale));

            using var memStream = new InMemoryRandomAccessStream();

            var useCustomJpegQuality = isJpeg && quality.HasValue;
            var options = new PdfPageRenderOptions
            {
                DestinationWidth = destWidth,
                DestinationHeight = destHeight,
                BackgroundColor = Color.FromArgb(255, 255, 255, 255),
                BitmapEncoderId = useCustomJpegQuality
                    ? BitmapEncoder.BmpEncoderId
                    : (isJpeg ? BitmapEncoder.JpegEncoderId : BitmapEncoder.PngEncoderId)
            };

            await page.RenderToStreamAsync(memStream, options).AsTask(ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();

            memStream.Seek(0);

            if (useCustomJpegQuality)
            {
                var decoder = await BitmapDecoder.CreateAsync(memStream).AsTask(ct).ConfigureAwait(false);
                using var softwareBitmap = await decoder.GetSoftwareBitmapAsync().AsTask(ct).ConfigureAwait(false);

                await using (var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 65536, useAsync: true))
                using (var ras = fileStream.AsRandomAccessStream())
                {
                    var qualityFactor = Math.Clamp(quality!.Value, 1, 100) / 100.0f;
                    var propertySet = new BitmapPropertySet
                    {
                        { "ImageQuality", new BitmapTypedValue(qualityFactor, PropertyType.Single) }
                    };

                    var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, ras, propertySet)
                        .AsTask(ct)
                        .ConfigureAwait(false);
                    encoder.SetSoftwareBitmap(softwareBitmap);
                    await encoder.FlushAsync().AsTask(ct).ConfigureAwait(false);
                }
            }
            else
            {
                using var readStream = memStream.AsStreamForRead();
                await using var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);
                await readStream.CopyToAsync(fileStream, ct).ConfigureAwait(false);
            }

            ct.ThrowIfCancellationRequested();
            File.Move(tempPath, targetPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { }
            }
        }
    }

    private static string ResolveUniqueFilePath(string directory, string baseName, string extensionWithoutDot)
    {
        var ext = "." + extensionWithoutDot.Trim().TrimStart('.').ToLowerInvariant();
        var candidate = Path.Combine(directory, baseName + ext);
        var counter = 1;

        while (File.Exists(candidate) || Directory.Exists(candidate))
        {
            candidate = Path.Combine(directory, $"{baseName} ({counter}){ext}");
            counter++;
        }

        return candidate;
    }
}
