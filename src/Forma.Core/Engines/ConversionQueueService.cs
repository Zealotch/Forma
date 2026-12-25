using System.Diagnostics;
using Forma.Core.Models;
using Forma.Core.Presets;

namespace Forma.Core.Engines;

/// <summary>Snapshot status dan progress satu item di antrean konversi.</summary>
public sealed record ConversionJobProgress(
    string InputPath,
    string? OutputPath,
    ConversionJobStatus Status,
    double Progress,
    string? ErrorMessage = null);

/// <summary>Orkestrator antrean konversi paralel dengan batas konkurensi.</summary>
public sealed class ConversionQueueService : IDisposable
{
    private readonly Dictionary<EngineType, IConversionEngine> _engines;
    private readonly SemaphoreSlim _semaphore;
    private readonly Lock _pathLock = new();
    private readonly HashSet<string> _reservedPaths = new(StringComparer.OrdinalIgnoreCase);

    public int MaxConcurrency { get; }

    public ConversionQueueService(
        IEnumerable<IConversionEngine>? engines = null,
        int? maxConcurrency = null)
    {
        var engineList = engines ?? [new ImageMagickEngine(), new FfmpegEngine()];
        _engines = engineList.ToDictionary(e => e.EngineType);

        MaxConcurrency = maxConcurrency.HasValue
            ? Math.Max(1, maxConcurrency.Value)
            : Math.Max(1, Environment.ProcessorCount / 2);

        _semaphore = new SemaphoreSlim(MaxConcurrency, MaxConcurrency);
    }

    /// <summary>Menjalankan konversi batch secara paralel tanpa saling menjatuhkan saat ada error.</summary>
    public async Task<IReadOnlyList<ConversionResult>> EnqueueBatchAsync(
        IReadOnlyList<string> inputPaths,
        ConversionPreset preset,
        string? outputDirectory = null,
        IProgress<ConversionJobProgress>? jobProgress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(inputPaths);
        ArgumentNullException.ThrowIfNull(preset);

        var tasks = new Task<ConversionResult>[inputPaths.Count];

        for (var i = 0; i < inputPaths.Count; i++)
        {
            var inputPath = inputPaths[i];
            tasks[i] = ProcessItemAsync(inputPath, preset, outputDirectory, jobProgress, ct);
        }

        return await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    /// <summary>Menjalankan konversi satu file melalui antrean konkurensi.</summary>
    public Task<ConversionResult> ConvertSingleAsync(
        string inputPath,
        ConversionPreset preset,
        string? outputDirectory = null,
        IProgress<ConversionJobProgress>? jobProgress = null,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
        ArgumentNullException.ThrowIfNull(preset);

        return ProcessItemAsync(inputPath, preset, outputDirectory, jobProgress, ct);
    }

    private async Task<ConversionResult> ProcessItemAsync(
        string inputPath,
        ConversionPreset preset,
        string? outputDirectory,
        IProgress<ConversionJobProgress>? jobProgress,
        CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        string? outputPath = null;
        var acquired = false;

        jobProgress?.Report(new ConversionJobProgress(inputPath, null, ConversionJobStatus.Pending, 0.0));

        try
        {
            await _semaphore.WaitAsync(ct).ConfigureAwait(false);
            acquired = true;

            ct.ThrowIfCancellationRequested();

            if (!_engines.TryGetValue(preset.Engine, out var engine))
            {
                var missingMsg = $"Conversion engine '{preset.Engine}' is not registered.";
                jobProgress?.Report(new ConversionJobProgress(inputPath, null, ConversionJobStatus.Failed, 0.0, missingMsg));
                return ConversionResult.Failed(inputPath, missingMsg, sw.Elapsed);
            }

            lock (_pathLock)
            {
                outputPath = OutputPathResolver.ResolveOutputPath(inputPath, preset.OutputExtension, outputDirectory, _reservedPaths);
            }

            jobProgress?.Report(new ConversionJobProgress(inputPath, outputPath, ConversionJobStatus.Running, 0.0));

            IProgress<double>? engineProgress = jobProgress is null
                ? null
                : new Progress<double>(p => jobProgress.Report(
                    new ConversionJobProgress(inputPath, outputPath, ConversionJobStatus.Running, p)));

            var result = await engine.ConvertAsync(inputPath, preset, outputPath, engineProgress, ct).ConfigureAwait(false);

            jobProgress?.Report(result.Success
                ? new ConversionJobProgress(inputPath, result.OutputPath, ConversionJobStatus.Completed, 100.0)
                : new ConversionJobProgress(inputPath, result.OutputPath, ConversionJobStatus.Failed, 0.0, result.ErrorMessage));

            return result;
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            const string cancelMsg = "Conversion cancelled.";
            jobProgress?.Report(new ConversionJobProgress(inputPath, outputPath, ConversionJobStatus.Cancelled, 0.0, cancelMsg));
            return ConversionResult.Failed(inputPath, cancelMsg, sw.Elapsed, outputPath);
        }
        catch (Exception ex)
        {
            sw.Stop();
            jobProgress?.Report(new ConversionJobProgress(inputPath, outputPath, ConversionJobStatus.Failed, 0.0, ex.Message));
            return ConversionResult.Failed(inputPath, ex.Message, sw.Elapsed, outputPath);
        }
        finally
        {
            if (outputPath is not null)
            {
                lock (_pathLock)
                {
                    _reservedPaths.Remove(outputPath);
                }
            }

            if (acquired)
            {
                _semaphore.Release();
            }
        }
    }

    public void Dispose() => _semaphore.Dispose();
}
