using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using Forma.Core.Models;

namespace Forma.App.ViewModels;

public sealed partial class ConversionJobItemViewModel : ObservableObject
{
    private CancellationTokenSource? _cts;

    public string FileName { get; }
    public string InputPath { get; }
    public IReadOnlyList<string> InputPaths { get; }
    public string PresetName { get; }
    public long? InputSizeBytes { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpenOutput))]
    public partial string? OutputPath { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeSummaryText))]
    [NotifyPropertyChangedFor(nameof(HasSizeSummary))]
    public partial long? OutputSizeBytes { get; set; }

    [ObservableProperty]
    public partial double Progress { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCancel))]
    [NotifyPropertyChangedFor(nameof(CanOpenOutput))]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(SizeSummaryText))]
    [NotifyPropertyChangedFor(nameof(HasSizeSummary))]
    public partial ConversionJobStatus Status { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial string ElapsedText { get; set; }

    public bool CanCancel => Status is ConversionJobStatus.Pending or ConversionJobStatus.Running;

    public bool CanOpenOutput => Status == ConversionJobStatus.Completed && !string.IsNullOrWhiteSpace(OutputPath);

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public string SizeSummaryText =>
        Status == ConversionJobStatus.Completed && InputSizeBytes.HasValue && OutputSizeBytes.HasValue
            ? FormatSizeDelta(InputSizeBytes.Value, OutputSizeBytes.Value)
            : string.Empty;

    public bool HasSizeSummary => !string.IsNullOrWhiteSpace(SizeSummaryText);

    public string StatusText => Status switch
    {
        ConversionJobStatus.Pending => "Queued",
        ConversionJobStatus.Running => $"{Progress:0}%",
        ConversionJobStatus.Completed => string.IsNullOrEmpty(ElapsedText) ? "Completed" : $"Completed ({ElapsedText})",
        ConversionJobStatus.Failed => "Failed",
        ConversionJobStatus.Cancelled => "Cancelled",
        _ => Status.ToString()
    };

    public CancellationToken Token
    {
        get
        {
            var cts = _cts;
            if (cts is null)
            {
                return CancellationToken.None;
            }

            try
            {
                return cts.Token;
            }
            catch (ObjectDisposedException)
            {
                return CancellationToken.None;
            }
        }
    }

    public ConversionJobItemViewModel(string inputPath, string presetName)
        : this([inputPath], presetName)
    {
    }

    public ConversionJobItemViewModel(IReadOnlyList<string> inputPaths, string presetName)
    {
        ArgumentNullException.ThrowIfNull(inputPaths);
        if (inputPaths.Count == 0)
        {
            throw new ArgumentException("At least one input path is required.", nameof(inputPaths));
        }

        InputPaths = inputPaths;
        InputPath = inputPaths[0];
        FileName = inputPaths.Count == 1
            ? Path.GetFileName(inputPaths[0])
            : $"{Path.GetFileName(inputPaths[0])} (+{inputPaths.Count - 1} more)";
        PresetName = presetName;
        InputSizeBytes = TryGetTotalInputSize(inputPaths);
        Status = ConversionJobStatus.Pending;
        ElapsedText = string.Empty;
        _cts = new CancellationTokenSource();
    }

    public void RefreshOutputSize()
    {
        if (!string.IsNullOrWhiteSpace(OutputPath))
        {
            OutputSizeBytes = TryGetOutputSize(OutputPath);
        }
    }

    partial void OnProgressChanged(double value)
    {
        if (Status == ConversionJobStatus.Running)
        {
            OnPropertyChanged(nameof(StatusText));
        }
    }

    partial void OnElapsedTextChanged(string value)
    {
        if (Status == ConversionJobStatus.Completed)
        {
            OnPropertyChanged(nameof(StatusText));
        }
    }

    public void Cancel()
    {
        try
        {
            _cts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public void DisposeCts()
    {
        var cts = Interlocked.Exchange(ref _cts, null);
        cts?.Dispose();
    }

    private static long? TryGetFileSize(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? info.Length : null;
        }
        catch
        {
            return null;
        }
    }

    private static long? TryGetTotalInputSize(IReadOnlyList<string> paths)
    {
        long total = 0;
        var hasAny = false;

        foreach (var path in paths)
        {
            var size = TryGetFileSize(path);
            if (size.HasValue)
            {
                total += size.Value;
                hasAny = true;
            }
        }

        return hasAny ? total : null;
    }

    private static long? TryGetOutputSize(string path)
    {
        var fileSize = TryGetFileSize(path);
        if (fileSize.HasValue)
        {
            return fileSize;
        }

        try
        {
            if (Directory.Exists(path))
            {
                long total = 0;
                foreach (var file in Directory.EnumerateFiles(path))
                {
                    var info = new FileInfo(file);
                    if (info.Exists)
                    {
                        total += info.Length;
                    }
                }

                return total > 0 ? total : null;
            }
        }
        catch
        {
        }

        return null;
    }

    private static string FormatSizeDelta(long inputBytes, long outputBytes)
    {
        var baseText = $"{FormatBytes(inputBytes)} \u2192 {FormatBytes(outputBytes)}";
        if (inputBytes <= 0)
        {
            return baseText;
        }

        var deltaPercent = (int)Math.Round(((double)(outputBytes - inputBytes) / inputBytes) * 100.0);
        var signText = deltaPercent > 0 ? $"+{deltaPercent}%" : $"{deltaPercent}%";
        return $"{baseText} ({signText})";
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = Math.Max(0, bytes);
        var unitIndex = 0;

        while (value >= 1024.0 && unitIndex < units.Length - 1)
        {
            value /= 1024.0;
            unitIndex++;
        }

        return unitIndex == 0
            ? $"{value:0} {units[unitIndex]}"
            : $"{value:0.#} {units[unitIndex]}";
    }
}
