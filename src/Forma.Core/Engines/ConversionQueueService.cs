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
    private readonly Lock _concurrencyLock = new();
    private readonly Lock _pathLock = new();
    private readonly HashSet<string> _reservedPaths = new(StringComparer.OrdinalIgnoreCase);
    private int _maxConcurrency;
    private int _permitsToAbsorb;
    private int _videoAcceleration;
    private bool _disposed;

    public int MaxConcurrency
    {
        get
        {
            lock (_concurrencyLock)
            {
                return _maxConcurrency;
            }
        }
    }

    public VideoAccelerationMode VideoAcceleration
    {
        get => (VideoAccelerationMode)Volatile.Read(ref _videoAcceleration);
        set => SetVideoAcceleration(value);
    }

    public ConversionQueueService(
        IEnumerable<IConversionEngine>? engines = null,
        int? maxConcurrency = null,
        VideoAccelerationMode videoAcceleration = VideoAccelerationMode.Cpu)
    {
        var engineList = engines ?? [new ImageMagickEngine(), new FfmpegEngine(videoAcceleration: videoAcceleration), new WindowsPdfEngine()];
        _engines = engineList.ToDictionary(e => e.EngineType);

        _maxConcurrency = maxConcurrency.HasValue
            ? Math.Max(1, maxConcurrency.Value)
            : Math.Max(1, Environment.ProcessorCount / 2);

        _videoAcceleration = (int)videoAcceleration;
        if (_engines.TryGetValue(EngineType.Ffmpeg, out var engine) && engine is FfmpegEngine ffmpegEngine)
        {
            ffmpegEngine.VideoAcceleration = videoAcceleration;
        }

        _semaphore = new SemaphoreSlim(_maxConcurrency, int.MaxValue);
    }

    /// <summary>Memperbarui batas konkurensi secara aman tanpa mengganggu job yang sedang berjalan.</summary>
    public void SetMaxConcurrency(int maxConcurrency)
    {
        var clamped = Math.Max(1, maxConcurrency);

        lock (_concurrencyLock)
        {
            if (_disposed || clamped == _maxConcurrency)
            {
                return;
            }

            if (clamped > _maxConcurrency)
            {
                var toAdd = clamped - _maxConcurrency;
                if (_permitsToAbsorb > 0)
                {
                    var absorbed = Math.Min(toAdd, _permitsToAbsorb);
                    _permitsToAbsorb -= absorbed;
                    toAdd -= absorbed;
                }

                if (toAdd > 0)
                {
                    _semaphore.Release(toAdd);
                }
            }
            else
            {
                var toRemove = _maxConcurrency - clamped;
                while (toRemove > 0 && _semaphore.Wait(0))
                {
                    toRemove--;
                }

                _permitsToAbsorb += toRemove;
            }

            _maxConcurrency = clamped;
        }
    }

    /// <summary>Memperbarui mode akselerasi video H.264 untuk job FFmpeg berikutnya.</summary>
    public void SetVideoAcceleration(VideoAccelerationMode mode)
    {
        Volatile.Write(ref _videoAcceleration, (int)mode);
        if (_engines.TryGetValue(EngineType.Ffmpeg, out var engine) && engine is FfmpegEngine ffmpegEngine)
        {
            ffmpegEngine.VideoAcceleration = mode;
        }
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

    /// <summary>Menjalankan konversi gabungan banyak file menjadi satu output (misal Merge to PDF).</summary>
    public async Task<ConversionResult> EnqueueMergedAsync(
        IReadOnlyList<string> inputPaths,
        ConversionPreset preset,
        string? outputDirectory = null,
        IProgress<ConversionJobProgress>? jobProgress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(inputPaths);
        ArgumentNullException.ThrowIfNull(preset);

        if (inputPaths.Count == 0)
        {
            return ConversionResult.Failed(string.Empty, "No input files provided for merge.", TimeSpan.Zero);
        }

        var sw = Stopwatch.StartNew();
        var primaryInput = inputPaths[0];
        string? outputPath = null;
        var acquired = false;

        jobProgress?.Report(new ConversionJobProgress(primaryInput, null, ConversionJobStatus.Pending, 0.0));

        try
        {
            await _semaphore.WaitAsync(ct).ConfigureAwait(false);
            acquired = true;

            ct.ThrowIfCancellationRequested();

            if (!_engines.TryGetValue(preset.Engine, out var engine) || engine is not ImageMagickEngine imageEngine)
            {
                var unsupportedMsg = $"Merge conversion is not supported by engine '{preset.Engine}'.";
                jobProgress?.Report(new ConversionJobProgress(primaryInput, null, ConversionJobStatus.Failed, 0.0, unsupportedMsg));
                return ConversionResult.Failed(primaryInput, unsupportedMsg, sw.Elapsed);
            }

            lock (_pathLock)
            {
                outputPath = OutputPathResolver.ResolveOutputPath(primaryInput, preset.OutputExtension, outputDirectory, _reservedPaths);
            }

            jobProgress?.Report(new ConversionJobProgress(primaryInput, outputPath, ConversionJobStatus.Running, 0.0));

            IProgress<double>? engineProgress = jobProgress is null
                ? null
                : new Progress<double>(p => jobProgress.Report(
                    new ConversionJobProgress(primaryInput, outputPath, ConversionJobStatus.Running, p)));

            var result = await imageEngine.ConvertMergedAsync(inputPaths, preset, outputPath, engineProgress, ct).ConfigureAwait(false);

            jobProgress?.Report(result.Success
                ? new ConversionJobProgress(primaryInput, result.OutputPath, ConversionJobStatus.Completed, 100.0)
                : new ConversionJobProgress(primaryInput, result.OutputPath, ConversionJobStatus.Failed, 0.0, result.ErrorMessage));

            return result;
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            const string cancelMsg = "Conversion cancelled.";
            jobProgress?.Report(new ConversionJobProgress(primaryInput, outputPath, ConversionJobStatus.Cancelled, 0.0, cancelMsg));
            return ConversionResult.Failed(primaryInput, cancelMsg, sw.Elapsed, outputPath);
        }
        catch (Exception ex)
        {
            sw.Stop();
            jobProgress?.Report(new ConversionJobProgress(primaryInput, outputPath, ConversionJobStatus.Failed, 0.0, ex.Message));
            return ConversionResult.Failed(primaryInput, ex.Message, sw.Elapsed, outputPath);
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
                ReleaseSlot();
            }
        }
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
                ReleaseSlot();
            }
        }
    }

    private void ReleaseSlot()
    {
        lock (_concurrencyLock)
        {
            if (_disposed)
            {
                return;
            }

            if (_permitsToAbsorb > 0)
            {
                _permitsToAbsorb--;
                return;
            }

            try
            {
                _semaphore.Release();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    public void Dispose()
    {
        lock (_concurrencyLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _semaphore.Dispose();
        }
    }
}
