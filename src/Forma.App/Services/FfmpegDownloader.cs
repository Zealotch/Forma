using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;

namespace Forma.App.Services;

public readonly record struct FfmpegDownloadProgress(double Percentage, string StatusText);

public sealed class FfmpegDownloader
{
    public const string PrimaryDownloadUrl =
        "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip";

    public const string FallbackDownloadUrl =
        "https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip";

    private const int BufferSize = 262144;

    private static readonly HttpClient SharedHttpClient = CreateHttpClient();

    public static string GetDefaultBinDirectory() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Forma",
            "bin");

    public async Task<string> DownloadAndInstallAsync(
        IProgress<FfmpegDownloadProgress>? progress = null,
        CancellationToken ct = default)
    {
        var binDir = GetDefaultBinDirectory();
        Directory.CreateDirectory(binDir);

        var finalExePath = Path.Combine(binDir, "ffmpeg.exe");
        var tempZipPath = Path.Combine(binDir, $"ffmpeg-download-{Guid.NewGuid():N}.zip.tmp");
        var tempExePath = Path.Combine(binDir, $"ffmpeg-{Guid.NewGuid():N}.exe.tmp");

        try
        {
            await DownloadArchiveWithFallbackAsync(tempZipPath, progress, ct);

            ct.ThrowIfCancellationRequested();
            progress?.Report(new FfmpegDownloadProgress(92, "Extracting ffmpeg.exe..."));

            await Task.Run(() => ExtractFfmpegBinary(tempZipPath, tempExePath, ct), ct);

            ct.ThrowIfCancellationRequested();
            progress?.Report(new FfmpegDownloadProgress(98, "Finalizing installation..."));

            File.Move(tempExePath, finalExePath, overwrite: true);

            progress?.Report(new FfmpegDownloadProgress(100, "FFmpeg installed successfully."));
            return finalExePath;
        }
        finally
        {
            TryDeleteFile(tempZipPath);
            TryDeleteFile(tempExePath);
        }
    }

    private static async Task DownloadArchiveWithFallbackAsync(
        string destinationZipPath,
        IProgress<FfmpegDownloadProgress>? progress,
        CancellationToken ct)
    {
        string[] mirrors = [PrimaryDownloadUrl, FallbackDownloadUrl];
        Exception? lastError = null;

        for (var i = 0; i < mirrors.Length; i++)
        {
            var isFallback = i > 0;
            progress?.Report(new FfmpegDownloadProgress(
                0,
                isFallback ? "Trying fallback FFmpeg mirror..." : "Connecting to FFmpeg mirror..."));

            try
            {
                await DownloadFromUrlAsync(mirrors[i], destinationZipPath, progress, ct);
                return;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (i < mirrors.Length - 1)
            {
                lastError = ex;
                TryDeleteFile(destinationZipPath);
            }
            catch (Exception ex)
            {
                lastError = ex;
            }
        }

        throw new HttpRequestException(
            $"Failed to download FFmpeg from all mirrors: {lastError?.Message}",
            lastError);
    }

    private static async Task DownloadFromUrlAsync(
        string url,
        string destinationZipPath,
        IProgress<FfmpegDownloadProgress>? progress,
        CancellationToken ct)
    {
        using var response = await SharedHttpClient.GetAsync(
            url,
            HttpCompletionOption.ResponseHeadersRead,
            ct);

        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength;
        await using var contentStream = await response.Content.ReadAsStreamAsync(ct);
        await using var zipFileStream = new FileStream(
            destinationZipPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: BufferSize,
            useAsync: true);

        var buffer = new byte[BufferSize];
        long totalRead = 0;
        long windowRead = 0;
        double smoothedBytesPerSec = 0;
        var totalTimer = Stopwatch.StartNew();
        var windowTimer = Stopwatch.StartNew();
        int bytesRead;

        while ((bytesRead = await contentStream.ReadAsync(buffer, ct)) > 0)
        {
            await zipFileStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
            totalRead += bytesRead;
            windowRead += bytesRead;

            if (windowTimer.ElapsedMilliseconds >= 150)
            {
                var windowSec = windowTimer.Elapsed.TotalSeconds;
                var instantRate = windowSec > 0 ? windowRead / windowSec : 0;
                smoothedBytesPerSec = smoothedBytesPerSec <= 0
                    ? instantRate
                    : (smoothedBytesPerSec * 0.65) + (instantRate * 0.35);

                windowRead = 0;
                windowTimer.Restart();
                ReportDownloadProgress(progress, totalRead, totalBytes, smoothedBytesPerSec);
            }
        }

        await zipFileStream.FlushAsync(ct);
        var avgRate = totalTimer.Elapsed.TotalSeconds > 0
            ? totalRead / totalTimer.Elapsed.TotalSeconds
            : smoothedBytesPerSec;
        ReportDownloadProgress(progress, totalRead, totalBytes, avgRate);
    }

    private static void ExtractFfmpegBinary(string zipPath, string destinationExePath, CancellationToken ct)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        var entry = archive.Entries.FirstOrDefault(
            e => Path.GetFileName(e.FullName).Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase));

        if (entry is null)
        {
            throw new InvalidDataException("Downloaded archive does not contain ffmpeg.exe.");
        }

        using var entryStream = entry.Open();
        using var outStream = new FileStream(
            destinationExePath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: BufferSize);

        var buffer = new byte[BufferSize];
        int bytesRead;
        while ((bytesRead = entryStream.Read(buffer, 0, buffer.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            outStream.Write(buffer, 0, bytesRead);
        }
    }

    private static void ReportDownloadProgress(
        IProgress<FfmpegDownloadProgress>? progress,
        long downloadedBytes,
        long? totalBytes,
        double bytesPerSecond)
    {
        if (progress is null)
        {
            return;
        }

        var downloadedMb = downloadedBytes / (1024.0 * 1024.0);
        var speedSuffix = bytesPerSecond > 0 ? $" \u2022 {FormatSpeed(bytesPerSecond)}" : string.Empty;

        if (totalBytes is > 0)
        {
            var ratio = Math.Clamp((double)downloadedBytes / totalBytes.Value, 0.0, 1.0);
            var scaledPercent = ratio * 90.0;
            var totalMb = totalBytes.Value / (1024.0 * 1024.0);
            var displayPercent = (int)Math.Round(ratio * 100.0);
            progress.Report(new FfmpegDownloadProgress(
                scaledPercent,
                $"Downloading FFmpeg... {downloadedMb:0.0} / {totalMb:0.0} MB ({displayPercent}%){speedSuffix}"));
        }
        else
        {
            progress.Report(new FfmpegDownloadProgress(
                50,
                $"Downloading FFmpeg... {downloadedMb:0.0} MB{speedSuffix}"));
        }
    }

    private static string FormatSpeed(double bytesPerSecond)
    {
        const double mb = 1024.0 * 1024.0;
        const double kb = 1024.0;

        return bytesPerSecond >= mb
            ? $"{bytesPerSecond / mb:0.0} MB/s"
            : $"{bytesPerSecond / kb:0} KB/s";
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Forma/1.0");
        return client;
    }
}
