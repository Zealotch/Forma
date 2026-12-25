using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Forma.Core.Engines;
using Forma.Core.Models;
using Forma.Core.Presets;
using Microsoft.Win32;

namespace Forma.App.ViewModels;

/// <summary>ViewModel utama aplikasi Forma untuk staging file, preset, dan antrean konversi.</summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly PresetStore _presetStore;
    private readonly ConversionQueueService _queueService;
    private readonly Dispatcher _dispatcher;
    private List<ConversionPreset> _allPresets = [];
    private bool _initialized;
    private bool _disposed;

    public ObservableCollection<string> StagedFiles { get; } = [];
    public ObservableCollection<ConversionPreset> AvailablePresets { get; } = [];
    public ObservableCollection<ConversionJobItemViewModel> Jobs { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartConversionCommand))]
    public partial ConversionPreset? SelectedPreset { get; set; }

    [ObservableProperty]
    public partial bool IsFfmpegMissing { get; set; }

    [ObservableProperty]
    public partial string StagedSummary { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ClearStagedFilesCommand))]
    [NotifyCanExecuteChangedFor(nameof(StartConversionCommand))]
    public partial bool HasStagedFiles { get; set; }

    [ObservableProperty]
    public partial bool HasJobs { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelAllCommand))]
    public partial bool HasActiveJobs { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ClearCompletedCommand))]
    public partial bool HasCompletedJobs { get; set; }

    private bool CanStartConversion => HasStagedFiles && SelectedPreset is not null;

    public MainViewModel(
        PresetStore? presetStore = null,
        ConversionQueueService? queueService = null,
        Dispatcher? dispatcher = null)
    {
        _presetStore = presetStore ?? new PresetStore();
        _queueService = queueService ?? new ConversionQueueService();
        _dispatcher = dispatcher ?? Application.Current.Dispatcher;
        StagedSummary = "Drop files here or click Add Files";
    }

    /// <summary>Memuat preset dan memeriksa ketersediaan FFmpeg.</summary>
    public async Task InitializeAsync()
    {
        if (_initialized)
        {
            return;
        }

        IsFfmpegMissing = FfmpegLocator.Find() is null;
        var loaded = await _presetStore.LoadAsync();
        _allPresets = [.. loaded];
        _initialized = true;

        RefreshAvailablePresets();
    }

    /// <summary>Menangani permintaan CLI atau IPC (staging atau konversi otomatis dengan preset).</summary>
    public async Task HandleIncomingRequestAsync(string? presetId, IReadOnlyList<string> filePaths)
    {
        if (!_initialized)
        {
            await InitializeAsync();
        }

        var validFiles = filePaths
            .Where(path => !string.IsNullOrWhiteSpace(path) && File.Exists(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (validFiles.Count == 0)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(presetId))
        {
            var matchedPreset = _allPresets.FirstOrDefault(
                p => p.Id.Equals(presetId, StringComparison.OrdinalIgnoreCase));

            if (matchedPreset is not null)
            {
                await EnqueueFilesAsync(validFiles, matchedPreset);
                return;
            }
        }

        AddStagedFiles(validFiles);
    }

    /// <summary>Menambahkan file ke area staging tanpa duplikasi.</summary>
    public void AddStagedFiles(IEnumerable<string> paths)
    {
        var existing = new HashSet<string>(StagedFiles, StringComparer.OrdinalIgnoreCase);
        var added = false;

        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                continue;
            }

            if (existing.Add(path))
            {
                StagedFiles.Add(path);
                added = true;
            }
        }

        if (added)
        {
            RefreshAvailablePresets();
        }
    }

    [RelayCommand]
    private void AddFiles()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select files to convert",
            Multiselect = true,
            CheckFileExists = true
        };

        if (dialog.ShowDialog() == true && dialog.FileNames.Length > 0)
        {
            AddStagedFiles(dialog.FileNames);
        }
    }

    [RelayCommand]
    private void RemoveStagedFile(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        if (StagedFiles.Remove(filePath))
        {
            RefreshAvailablePresets();
        }
    }

    [RelayCommand(CanExecute = nameof(HasStagedFiles))]
    private void ClearStagedFiles()
    {
        StagedFiles.Clear();
        RefreshAvailablePresets();
    }

    [RelayCommand(CanExecute = nameof(CanStartConversion))]
    private async Task StartConversionAsync()
    {
        var preset = SelectedPreset;
        if (preset is null || StagedFiles.Count == 0)
        {
            return;
        }

        var filesToConvert = StagedFiles.ToList();
        StagedFiles.Clear();
        RefreshAvailablePresets();

        await EnqueueFilesAsync(filesToConvert, preset);
    }

    [RelayCommand]
    private void CancelJob(ConversionJobItemViewModel? job)
    {
        job?.Cancel();
    }

    [RelayCommand(CanExecute = nameof(HasActiveJobs))]
    private void CancelAll()
    {
        foreach (var job in Jobs)
        {
            if (job.CanCancel)
            {
                job.Cancel();
            }
        }
    }

    [RelayCommand(CanExecute = nameof(HasCompletedJobs))]
    private void ClearCompleted()
    {
        for (var i = Jobs.Count - 1; i >= 0; i--)
        {
            var job = Jobs[i];
            if (!job.CanCancel)
            {
                job.DisposeCts();
                Jobs.RemoveAt(i);
            }
        }

        UpdateJobFlags();
    }

    [RelayCommand]
    private void OpenOutputFolder(ConversionJobItemViewModel? job)
    {
        if (job is null || string.IsNullOrWhiteSpace(job.OutputPath))
        {
            return;
        }

        try
        {
            string? args = null;
            if (File.Exists(job.OutputPath))
            {
                args = $"/select,\"{job.OutputPath}\"";
            }
            else
            {
                var parentDir = Path.GetDirectoryName(job.OutputPath);
                if (!string.IsNullOrWhiteSpace(parentDir) && Directory.Exists(parentDir))
                {
                    args = $"\"{parentDir}\"";
                }
            }

            if (args is null)
            {
                return;
            }

            Process.Start(new ProcessStartInfo("explorer.exe", args)
            {
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }

    private Task EnqueueFilesAsync(IReadOnlyList<string> filePaths, ConversionPreset preset)
    {
        var tasks = new List<Task>(filePaths.Count);

        foreach (var filePath in filePaths)
        {
            var job = new ConversionJobItemViewModel(filePath, preset.Name);
            Jobs.Insert(0, job);
            tasks.Add(RunSingleJobAsync(job, preset));
        }

        UpdateJobFlags();
        return Task.WhenAll(tasks);
    }

    private async Task RunSingleJobAsync(ConversionJobItemViewModel job, ConversionPreset preset)
    {
        var progress = new Progress<ConversionJobProgress>(update =>
        {
            _dispatcher.InvokeAsync(() =>
            {
                job.OutputPath = update.OutputPath ?? job.OutputPath;
                job.Status = update.Status;
                job.Progress = update.Progress;
                if (!string.IsNullOrWhiteSpace(update.ErrorMessage))
                {
                    job.ErrorMessage = update.ErrorMessage;
                }

                UpdateJobFlags();
            });
        });

        var token = job.Token;

        try
        {
            var result = await _queueService.ConvertSingleAsync(
                job.InputPath,
                preset,
                outputDirectory: null,
                jobProgress: progress,
                ct: token);

            await _dispatcher.InvokeAsync(() =>
            {
                job.OutputPath = result.OutputPath ?? job.OutputPath;
                job.ElapsedText = FormatElapsed(result.Elapsed);

                if (result.Success)
                {
                    job.Status = ConversionJobStatus.Completed;
                    job.Progress = 100.0;
                    job.ErrorMessage = null;
                }
                else if (token.IsCancellationRequested)
                {
                    job.Status = ConversionJobStatus.Cancelled;
                    job.ErrorMessage = result.ErrorMessage;
                }
                else
                {
                    job.Status = ConversionJobStatus.Failed;
                    job.ErrorMessage = result.ErrorMessage;
                }

                UpdateJobFlags();
            });
        }
        finally
        {
            job.DisposeCts();
        }
    }

    private void RefreshAvailablePresets()
    {
        var previousSelectedId = SelectedPreset?.Id;
        IEnumerable<ConversionPreset> filtered;

        if (StagedFiles.Count == 0)
        {
            filtered = _allPresets;
            StagedSummary = "Drop files here or click Add Files";
            HasStagedFiles = false;
        }
        else
        {
            var extensions = StagedFiles
                .Select(path => Path.GetExtension(path)?.TrimStart('.').ToLowerInvariant() ?? string.Empty)
                .Where(ext => ext.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            filtered = extensions.Count == 0
                ? []
                : _allPresets.Where(preset => extensions.All(preset.SupportsExtension));

            HasStagedFiles = true;
            var extLabel = extensions.Count > 0 ? string.Join(", ", extensions.Select(e => "." + e)) : "unknown";
            StagedSummary = StagedFiles.Count == 1
                ? $"1 file ready ({extLabel})"
                : $"{StagedFiles.Count} files ready ({extLabel})";
        }

        AvailablePresets.Clear();
        foreach (var preset in filtered)
        {
            AvailablePresets.Add(preset);
        }

        SelectedPreset = AvailablePresets.FirstOrDefault(p => p.Id == previousSelectedId)
            ?? AvailablePresets.FirstOrDefault();

        StartConversionCommand.NotifyCanExecuteChanged();
    }

    private void UpdateJobFlags()
    {
        HasJobs = Jobs.Count > 0;
        HasActiveJobs = Jobs.Any(j => j.CanCancel);
        HasCompletedJobs = Jobs.Any(j => !j.CanCancel);
    }

    private static string FormatElapsed(TimeSpan elapsed) =>
        elapsed.TotalMinutes >= 1.0
            ? $"{(int)elapsed.TotalMinutes}m {elapsed.Seconds}s"
            : $"{elapsed.TotalSeconds:0.0}s";

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        foreach (var job in Jobs)
        {
            job.Cancel();
            job.DisposeCts();
        }

        _queueService.Dispose();
    }
}
