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
    private int _videoAcceleration;

    public EngineType EngineType => EngineType.Ffmpeg;

    public VideoAccelerationMode VideoAcceleration
    {
        get => (VideoAccelerationMode)Volatile.Read(ref _videoAcceleration);
        set => Volatile.Write(ref _videoAcceleration, (int)value);
    }

    public FfmpegEngine(
        Func<string?>? ffmpegFinder = null,
        VideoAccelerationMode videoAcceleration = VideoAccelerationMode.Cpu)
    {
        _ffmpegFinder = ffmpegFinder ?? FfmpegLocator.Find;
        _videoAcceleration = (int)videoAcceleration;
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
            return ConversionResult.Failed(inputPath, $"Input file not found: {inputPath}", sw.Elapsed);
        }

        var ffmpegPath = _ffmpegFinder();
        if (string.IsNullOrWhiteSpace(ffmpegPath))
        {
            return ConversionResult.Failed(
                inputPath,
                "FFmpeg not found. Place ffmpeg.exe in %LOCALAPPDATA%\\Forma\\bin\\, the Forma app folder, or add it to system PATH.",
                sw.Elapsed);
        }

        var outputDir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        var tempPath = OutputPathResolver.GetTempPath(outputPath, preserveExtension: true);
        var baseArgs = string.IsNullOrWhiteSpace(preset.ExtraArgs)
            ? []
            : SplitArguments(preset.ExtraArgs).ToList();

        try
        {
            AttemptResult attempt;

            if (TryBuildHardwareArgs(baseArgs, VideoAcceleration, out var hardwareArgs))
            {
                attempt = await ExecuteAttemptAsync(ffmpegPath, inputPath, hardwareArgs, tempPath, progress, ct)
                    .ConfigureAwait(false);

                if (!attempt.Success && !ct.IsCancellationRequested)
                {
                    TryDeleteFile(tempPath);
                    progress?.Report(0.0);

                    attempt = await ExecuteAttemptAsync(ffmpegPath, inputPath, baseArgs, tempPath, progress, ct)
                        .ConfigureAwait(false);
                }
            }
            else
            {
                attempt = await ExecuteAttemptAsync(ffmpegPath, inputPath, baseArgs, tempPath, progress, ct)
                    .ConfigureAwait(false);
            }

            ct.ThrowIfCancellationRequested();

            if (attempt.Success && File.Exists(tempPath))
            {
                File.Move(tempPath, outputPath, overwrite: true);
                progress?.Report(100.0);
                sw.Stop();
                return ConversionResult.Succeeded(inputPath, outputPath, sw.Elapsed);
            }

            sw.Stop();
            return ConversionResult.Failed(
                inputPath,
                attempt.ErrorDetail ?? "FFmpeg conversion failed.",
                sw.Elapsed,
                outputPath);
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
            TryDeleteFile(tempPath);
        }
    }

    private static async Task<AttemptResult> ExecuteAttemptAsync(
        string ffmpegPath,
        string inputPath,
        IReadOnlyList<string> extraArgs,
        string tempPath,
        IProgress<double>? progress,
        CancellationToken ct)
    {
        var startInfo = BuildStartInfo(ffmpegPath, inputPath, extraArgs, tempPath);
        using var process = new Process { StartInfo = startInfo };

        try
        {
            if (!process.Start())
            {
                return new AttemptResult(false, "Failed to start FFmpeg process.");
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
                return new AttemptResult(true, null);
            }

            var detail = stderrTail.Count > 0
                ? string.Join(Environment.NewLine, stderrTail)
                : $"FFmpeg exited with code {process.ExitCode}.";

            return new AttemptResult(false, detail);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }
        catch (Exception ex)
        {
            TryKill(process);
            return new AttemptResult(false, ex.Message);
        }
    }

    private static bool TryBuildHardwareArgs(
        IReadOnlyList<string> baseArgs,
        VideoAccelerationMode mode,
        out List<string> hardwareArgs)
    {
        hardwareArgs = [];

        if (mode == VideoAccelerationMode.Cpu || baseArgs.Count < 2)
        {
            return false;
        }

        var (hardwareEncoder, qualityFlag) = mode switch
        {
            VideoAccelerationMode.Nvenc => ("h264_nvenc", "-cq"),
            VideoAccelerationMode.Qsv => ("h264_qsv", "-global_quality"),
            _ => (null, null)
        };

        if (hardwareEncoder is null || qualityFlag is null || !UsesLibx264(baseArgs))
        {
            return false;
        }

        hardwareArgs = new List<string>(baseArgs.Count);

        for (var i = 0; i < baseArgs.Count; i++)
        {
            var arg = baseArgs[i];
            if (arg.Equals("-c:v", StringComparison.OrdinalIgnoreCase) &&
                i + 1 < baseArgs.Count &&
                baseArgs[i + 1].Equals("libx264", StringComparison.OrdinalIgnoreCase))
            {
                hardwareArgs.Add(arg);
                hardwareArgs.Add(hardwareEncoder);
                i++;
                continue;
            }

            if (arg.Equals("-crf", StringComparison.OrdinalIgnoreCase) &&
                i + 1 < baseArgs.Count)
            {
                hardwareArgs.Add(qualityFlag);
                hardwareArgs.Add(baseArgs[i + 1]);
                i++;
                continue;
            }

            hardwareArgs.Add(arg);
        }

        return true;
    }

    private static bool UsesLibx264(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count - 1; i++)
        {
            if (args[i].Equals("-c:v", StringComparison.OrdinalIgnoreCase) &&
                args[i + 1].Equals("libx264", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static ProcessStartInfo BuildStartInfo(
        string ffmpegPath,
        string inputPath,
        IReadOnlyList<string> extraArgs,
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

        foreach (var arg in extraArgs)
        {
            psi.ArgumentList.Add(arg);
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

    private static void TryDeleteFile(string path)
    {
        if (File.Exists(path))
        {
            try { File.Delete(path); } catch { }
        }
    }

    private readonly record struct AttemptResult(bool Success, string? ErrorDetail);

    [GeneratedRegex(@"Duration:\s*(\d{2}):(\d{2}):(\d{2}(?:\.\d+)?)", RegexOptions.Compiled)]
    private static partial Regex DurationRegex();

    [GeneratedRegex(@"time=(\d{2}):(\d{2}):(\d{2}(?:\.\d+)?)", RegexOptions.Compiled)]
    private static partial Regex TimeRegex();
}
