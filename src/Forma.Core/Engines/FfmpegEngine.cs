using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Forma.Core.Models;
using Forma.Core.Presets;

namespace Forma.Core.Engines;

/// <summary>Mesin konversi audio/video berbasis proses eksternal FFmpeg.</summary>
public sealed partial class FfmpegEngine : IConversionEngine
{
    private readonly Func<string?> _ffmpegFinder;

    public EngineType EngineType => EngineType.Ffmpeg;

    public FfmpegEngine(Func<string?>? ffmpegFinder = null)
    {
        _ffmpegFinder = ffmpegFinder ?? FfmpegLocator.Find;
    }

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

        var ffmpegPath = _ffmpegFinder();
        if (string.IsNullOrWhiteSpace(ffmpegPath))
        {
            return ConversionResult.Failed(
                inputPath,
                "FFmpeg tidak ditemukan. Letakkan ffmpeg.exe di %LOCALAPPDATA%\\Forma\\bin\\, folder aplikasi Forma, atau pastikan tersedia di PATH sistem.",
                sw.Elapsed);
        }

        var outputDir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        var tempPath = OutputPathResolver.GetTempPath(outputPath, preserveExtension: true);
        var startInfo = BuildStartInfo(ffmpegPath, inputPath, preset, tempPath);

        using var process = new Process { StartInfo = startInfo };

        try
        {
            if (!process.Start())
            {
                return ConversionResult.Failed(inputPath, "Gagal memulai proses FFmpeg.", sw.Elapsed, outputPath);
            }

            long totalDurationUs = 0;
            var stderrTail = new Queue<string>(8);

            using var cancelRegistration = ct.Register(() => TryKill(process));

            var stdoutTask = ReadStdoutProgressAsync(
                process.StandardOutput,
                () => Interlocked.Read(ref totalDurationUs),
                progress,
                ct);

            var stderrTask = ReadStderrAsync(
                process.StandardError,
                durationUs => Interlocked.Exchange(ref totalDurationUs, durationUs),
                () => Interlocked.Read(ref totalDurationUs),
                stderrTail,
                progress,
                ct);

            await Task.WhenAll(stdoutTask, stderrTask).ConfigureAwait(false);
            await process.WaitForExitAsync(ct).ConfigureAwait(false);

            ct.ThrowIfCancellationRequested();

            if (process.ExitCode == 0 && File.Exists(tempPath))
            {
                File.Move(tempPath, outputPath, overwrite: true);
                progress?.Report(100.0);
                sw.Stop();
                return ConversionResult.Succeeded(inputPath, outputPath, sw.Elapsed);
            }

            var detail = stderrTail.Count > 0
                ? string.Join(Environment.NewLine, stderrTail)
                : $"FFmpeg berhenti dengan kode keluar {process.ExitCode}.";

            sw.Stop();
            return ConversionResult.Failed(inputPath, detail, sw.Elapsed, outputPath);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }
        catch (Exception ex)
        {
            TryKill(process);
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

    private static ProcessStartInfo BuildStartInfo(
        string ffmpegPath,
        string inputPath,
        ConversionPreset preset,
        string tempPath)
    {
        var psi = new ProcessStartInfo
        {
            FileName = ffmpegPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        psi.ArgumentList.Add("-hide_banner");
        psi.ArgumentList.Add("-y");
        psi.ArgumentList.Add("-i");
        psi.ArgumentList.Add(inputPath);
        psi.ArgumentList.Add("-progress");
        psi.ArgumentList.Add("pipe:1");
        psi.ArgumentList.Add("-nostats");

        if (!string.IsNullOrWhiteSpace(preset.ExtraArgs))
        {
            foreach (var arg in SplitArguments(preset.ExtraArgs))
            {
                psi.ArgumentList.Add(arg);
            }
        }

        psi.ArgumentList.Add(tempPath);
        return psi;
    }

    private static async Task ReadStdoutProgressAsync(
        StreamReader reader,
        Func<long> getTotalDurationUs,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            if (line.StartsWith("out_time_us=", StringComparison.Ordinal))
            {
                if (long.TryParse(line.AsSpan("out_time_us=".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var outTimeUs))
                {
                    ReportProgress(outTimeUs, getTotalDurationUs(), progress);
                }
            }
            else if (line.Equals("progress=end", StringComparison.Ordinal))
            {
                progress?.Report(100.0);
            }
        }
    }

    private static async Task ReadStderrAsync(
        StreamReader reader,
        Action<long> setTotalDurationUs,
        Func<long> getTotalDurationUs,
        Queue<string> stderrTail,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                if (stderrTail.Count >= 6)
                {
                    stderrTail.Dequeue();
                }

                stderrTail.Enqueue(line);
            }

            var durationMatch = DurationRegex().Match(line);
            if (durationMatch.Success && TryParseTimestampUs(durationMatch, out var durationUs) && durationUs > 0)
            {
                setTotalDurationUs(durationUs);
            }

            var timeMatch = TimeRegex().Match(line);
            if (timeMatch.Success && TryParseTimestampUs(timeMatch, out var currentUs))
            {
                ReportProgress(currentUs, getTotalDurationUs(), progress);
            }
        }
    }

    private static void ReportProgress(long currentUs, long totalUs, IProgress<double>? progress)
    {
        if (progress is null || totalUs <= 0 || currentUs < 0)
        {
            return;
        }

        var percent = Math.Clamp((double)currentUs / totalUs * 100.0, 0.0, 100.0);
        progress.Report(percent);
    }

    private static bool TryParseTimestampUs(Match match, out long microseconds)
    {
        microseconds = 0;
        if (!int.TryParse(match.Groups[1].ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hours) ||
            !int.TryParse(match.Groups[2].ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes) ||
            !double.TryParse(match.Groups[3].ValueSpan, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds))
        {
            return false;
        }

        var totalSeconds = (hours * 3600.0) + (minutes * 60.0) + seconds;
        microseconds = (long)(totalSeconds * 1_000_000.0);
        return true;
    }

    private static IEnumerable<string> SplitArguments(string commandLine)
    {
        var current = new StringBuilder();
        var inDoubleQuotes = false;
        var inSingleQuotes = false;

        foreach (var ch in commandLine)
        {
            if (ch == '"' && !inSingleQuotes)
            {
                inDoubleQuotes = !inDoubleQuotes;
                continue;
            }

            if (ch == '\'' && !inDoubleQuotes)
            {
                inSingleQuotes = !inSingleQuotes;
                continue;
            }

            if (char.IsWhiteSpace(ch) && !inDoubleQuotes && !inSingleQuotes)
            {
                if (current.Length > 0)
                {
                    yield return current.ToString();
                    current.Clear();
                }

                continue;
            }

            current.Append(ch);
        }

        if (current.Length > 0)
        {
            yield return current.ToString();
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
        }
    }

    [GeneratedRegex(@"Duration:\s*(\d{2}):(\d{2}):(\d{2}(?:\.\d+)?)", RegexOptions.Compiled)]
    private static partial Regex DurationRegex();

    [GeneratedRegex(@"time=(\d{2}):(\d{2}):(\d{2}(?:\.\d+)?)", RegexOptions.Compiled)]
    private static partial Regex TimeRegex();
}
