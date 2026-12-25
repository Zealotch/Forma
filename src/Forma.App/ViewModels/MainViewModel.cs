using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Forma.App.Services;
using Forma.Core.Engines;
using Forma.Core.Models;
using Forma.Core.Presets;
using Microsoft.Win32;

namespace Forma.App.ViewModels;

public sealed record VideoAccelerationOption(string Value, string DisplayName);

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly PresetStore _presetStore;
    private readonly ConversionQueueService _queueService;
    private readonly AppSettingsStore _settingsStore;
    private readonly FfmpegDownloader _ffmpegDownloader;
    private readonly Dispatcher _dispatcher;
    private readonly List<string> _pendingClipboardOutputs = [];
    private List<ConversionPreset> _allPresets = [];
    private AppSettings _settings;
    private CancellationTokenSource? _autoCloseCts;
    private CancellationTokenSource? _ffmpegDownloadCts;
    private bool _settingsLoaded;
    private bool _initialized;
    private bool _disposed;

    public event Action? RequestClose;

    public ObservableCollection<string> StagedFiles { get; } = [];
    public ObservableCollection<ConversionPreset> AvailablePresets { get; } = [];
    public ObservableCollection<ConversionJobItemViewModel> Jobs { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFullMode))]
    [NotifyPropertyChangedFor(nameof(ShowConvertTab))]
    [NotifyPropertyChangedFor(nameof(ShowSettingsTab))]
    public partial bool IsCompactMode { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConvertTabSelected))]
    [NotifyPropertyChangedFor(nameof(IsSettingsTabSelected))]
    [NotifyPropertyChangedFor(nameof(ShowConvertTab))]
    [NotifyPropertyChangedFor(nameof(ShowSettingsTab))]
    public partial int SelectedTabIndex { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartConversionCommand))]
    public partial ConversionPreset? SelectedPreset { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FfmpegPillText))]
    [NotifyPropertyChangedFor(nameof(FfmpegStatusLabel))]
    [NotifyPropertyChangedFor(nameof(FfmpegDetailText))]
    [NotifyPropertyChangedFor(nameof(ShowDownloadFfmpegButton))]
    [NotifyCanExecuteChangedFor(nameof(DownloadFfmpegCommand))]
    public partial bool IsFfmpegMissing { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FfmpegDetailText))]
    public partial string? FfmpegPath { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowDownloadFfmpegButton))]
    [NotifyPropertyChangedFor(nameof(ShowFfmpegDownloadResult))]
    [NotifyCanExecuteChangedFor(nameof(DownloadFfmpegCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelFfmpegDownloadCommand))]
    public partial bool IsDownloadingFfmpeg { get; set; }

    [ObservableProperty]
    public partial double FfmpegDownloadProgress { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFfmpegDownloadStatus))]
    [NotifyPropertyChangedFor(nameof(ShowFfmpegDownloadResult))]
    public partial string? FfmpegDownloadStatus { get; set; }

    [ObservableProperty]
    public partial bool AutoCloseAfterContextMenu { get; set; }

    [ObservableProperty]
    public partial int MaxSimultaneousConversions { get; set; }

    [ObservableProperty]
    public partial string VideoHardwareAcceleration { get; set; }

    [ObservableProperty]
    public partial bool CopyResultToClipboard { get; set; }

    [ObservableProperty]
    public partial bool MoveOriginalToRecycleBin { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsContextMenuPositionDefault))]
    [NotifyPropertyChangedFor(nameof(IsContextMenuPositionBottom))]
    [NotifyPropertyChangedFor(nameof(IsContextMenuPositionTop))]
    public partial string ContextMenuPosition { get; set; }

    [ObservableProperty]
    public partial bool IsAutoClosing { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ContextMenuStatusLabel))]
    [NotifyCanExecuteChangedFor(nameof(RemoveContextMenuCommand))]
    public partial bool IsContextMenuInstalled { get; set; }

    [ObservableProperty]
    public partial string ContextMenuRegisteredPath { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasContextMenuFeedback))]
    public partial string? ContextMenuFeedback { get; set; }

    [ObservableProperty]
    public partial bool IsRunningFromBuildOutput { get; set; }

    [ObservableProperty]
    public partial string StagedSummary { get; set; }

    [ObservableProperty]
    public partial string CompactStatusTitle { get; set; }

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

    public bool IsFullMode => !IsCompactMode;
    public bool IsConvertTabSelected => SelectedTabIndex == 0;
    public bool IsSettingsTabSelected => SelectedTabIndex == 1;
    public bool ShowConvertTab => IsFullMode && IsConvertTabSelected;
    public bool ShowSettingsTab => IsFullMode && IsSettingsTabSelected;

    public string FfmpegPillText => IsFfmpegMissing ? "FFmpeg Missing" : "FFmpeg Ready";
    public string FfmpegStatusLabel => IsFfmpegMissing ? "Not Found" : "Ready";
    public string FfmpegDetailText => IsFfmpegMissing
        ? "Image conversion is active. Place ffmpeg.exe in %LOCALAPPDATA%\\Forma\\bin or add it to system PATH for audio & video."
        : FfmpegPath ?? "Available on system PATH";

    public string ContextMenuStatusLabel => IsContextMenuInstalled ? "Installed" : "Not Installed";
    public bool HasContextMenuFeedback => !string.IsNullOrWhiteSpace(ContextMenuFeedback);
    public bool ShowDownloadFfmpegButton => IsFfmpegMissing && !IsDownloadingFfmpeg;
    public bool HasFfmpegDownloadStatus => !string.IsNullOrWhiteSpace(FfmpegDownloadStatus);
    public bool ShowFfmpegDownloadResult => !IsDownloadingFfmpeg && HasFfmpegDownloadStatus;
    public bool IsContextMenuPositionDefault => string.Equals(ContextMenuPosition, "Default", StringComparison.OrdinalIgnoreCase);
    public bool IsContextMenuPositionBottom => string.Equals(ContextMenuPosition, "Bottom", StringComparison.OrdinalIgnoreCase);
    public bool IsContextMenuPositionTop => string.Equals(ContextMenuPosition, "Top", StringComparison.OrdinalIgnoreCase);
    public int MaxProcessorCount { get; } = AppSettingsStore.MaxProcessorCount;
    public IReadOnlyList<VideoAccelerationOption> VideoAccelerationOptions { get; } =
    [
        new("Cpu", "CPU (Default)"),
        new("Nvenc", "NVIDIA NVENC"),
        new("Qsv", "Intel QSV")
    ];
    public string CurrentExePath { get; }

    private bool CanStartConversion => HasStagedFiles && SelectedPreset is not null;
    private bool CanDownloadFfmpeg => IsFfmpegMissing && !IsDownloadingFfmpeg;

    public MainViewModel(
        PresetStore? presetStore = null,
        ConversionQueueService? queueService = null,
        AppSettingsStore? settingsStore = null,
        FfmpegDownloader? ffmpegDownloader = null,
        Dispatcher? dispatcher = null)
    {
        _presetStore = presetStore ?? new PresetStore();
        _settingsStore = settingsStore ?? new AppSettingsStore();
        _ffmpegDownloader = ffmpegDownloader ?? new FfmpegDownloader();
        _dispatcher = dispatcher ?? Application.Current.Dispatcher;

        _settings = _settingsStore.Load();

        _queueService = queueService ?? new ConversionQueueService(
            maxConcurrency: _settings.MaxSimultaneousConversions,
            videoAcceleration: AppSettingsStore.ParseVideoAccelerationMode(_settings.VideoHardwareAcceleration));

        CurrentExePath = Environment.ProcessPath
            ?? Path.Combine(AppContext.BaseDirectory, "Forma.exe");

        IsRunningFromBuildOutput = DetectBuildOutputPath(CurrentExePath);

        AutoCloseAfterContextMenu = _settings.AutoCloseAfterContextMenu;
        ContextMenuPosition = _settings.ContextMenuPosition;
        MaxSimultaneousConversions = _settings.MaxSimultaneousConversions;
        VideoHardwareAcceleration = _settings.VideoHardwareAcceleration;
        CopyResultToClipboard = _settings.CopyResultToClipboard;
        MoveOriginalToRecycleBin = _settings.MoveOriginalToRecycleBin;
        _settingsLoaded = true;

        StagedSummary = "Drop files here or click Add Files";
        CompactStatusTitle = "Conversion Queue";
        ContextMenuRegisteredPath = "Not registered";
    }

    public async Task InitializeAsync()
    {
        if (_initialized)
        {
            return;
        }

        RefreshEnvironmentStatus();
        var loaded = await _presetStore.LoadAsync();
        _allPresets = [.. loaded];
        _initialized = true;

        RefreshAvailablePresets();
    }

    public void ApplyLaunchMode(CliRequest request)
    {
        CancelAutoClose();

        if (request.IsAutoConvert)
        {
            IsCompactMode = true;
            SelectedTabIndex = 0;
        }
        else if (request.OpenSettings)
        {
            IsCompactMode = false;
            SelectedTabIndex = 1;
        }
        else
        {
            IsCompactMode = false;
            SelectedTabIndex = 0;
        }
    }

    public async Task HandleIncomingIpcAsync(IpcPayload payload)
    {
        CancelAutoClose();

        var isAutoConvert = !string.IsNullOrWhiteSpace(payload.PresetId) && payload.FilePaths.Length > 0;

        if (isAutoConvert)
        {
            if (!IsCompactMode)
            {
                SelectedTabIndex = 0;
            }

            await HandleIncomingRequestAsync(payload.PresetId, payload.FilePaths);
            return;
        }

        if (payload.OpenSettings)
        {
            IsCompactMode = false;
            SelectedTabIndex = 1;
            RefreshEnvironmentStatus();
            return;
        }

        IsCompactMode = false;
        SelectedTabIndex = 0;

        if (payload.FilePaths.Length > 0)
        {
            await HandleIncomingRequestAsync(null, payload.FilePaths);
        }
    }

    public async Task HandleIncomingRequestAsync(string? presetId, IReadOnlyList<string> filePaths)
    {
        if (!_initialized)
        {
            await InitializeAsync();
        }

        CancelAutoClose();

        var validFiles = filePaths
            .Where(path => !string.IsNullOrWhiteSpace(path) && File.Exists(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (validFiles.Count == 0)
        {
            if (IsCompactMode && !HasJobs)
            {
                IsCompactMode = false;
            }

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

            if (IsCompactMode)
            {
                IsCompactMode = false;
            }
        }

        AddStagedFiles(validFiles);
    }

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
            if (IsCompactMode)
            {
                CancelAutoClose();
                IsCompactMode = false;
            }

            SelectedTabIndex = 0;
            RefreshAvailablePresets();
        }
    }

    public void RefreshEnvironmentStatus()
    {
        FfmpegPath = FfmpegLocator.Find();
        IsFfmpegMissing = string.IsNullOrWhiteSpace(FfmpegPath);

        var cmStatus = ContextMenuManager.GetStatus();
        IsContextMenuInstalled = cmStatus.IsInstalled;
        ContextMenuRegisteredPath = cmStatus.IsInstalled
            ? cmStatus.RegisteredExePath ?? "Registered"
            : "Not registered";
    }

    partial void OnAutoCloseAfterContextMenuChanged(bool value)
    {
        if (!_settingsLoaded)
        {
            return;
        }

        _settings = _settings with { AutoCloseAfterContextMenu = value };
        SaveSettingsSafely();

        if (!value)
        {
            CancelAutoClose();
        }
    }

    partial void OnMaxSimultaneousConversionsChanged(int value)
    {
        if (!_settingsLoaded)
        {
            return;
        }

        var clamped = Math.Clamp(value, 1, MaxProcessorCount);
        _queueService.SetMaxConcurrency(clamped);
        _settings = _settings with { MaxSimultaneousConversions = clamped };
        SaveSettingsSafely();
    }

    partial void OnVideoHardwareAccelerationChanged(string value)
    {
        if (!_settingsLoaded)
        {
            return;
        }

        var normalized = AppSettingsStore.NormalizeVideoHardwareAcceleration(value);
        _queueService.SetVideoAcceleration(AppSettingsStore.ParseVideoAccelerationMode(normalized));
        _settings = _settings with { VideoHardwareAcceleration = normalized };
        SaveSettingsSafely();
    }

    partial void OnCopyResultToClipboardChanged(bool value)
    {
        if (!_settingsLoaded)
        {
            return;
        }

        _settings = _settings with { CopyResultToClipboard = value };
        SaveSettingsSafely();

        if (!value)
        {
            _pendingClipboardOutputs.Clear();
        }
    }

    partial void OnMoveOriginalToRecycleBinChanged(bool value)
    {
        if (!_settingsLoaded)
        {
            return;
        }

        _settings = _settings with { MoveOriginalToRecycleBin = value };
        SaveSettingsSafely();
    }

    private void SaveSettingsSafely()
    {
        try
        {
            _settingsStore.Save(_settings);
        }
        catch
        {
        }
    }

    [RelayCommand]
    private void ExpandToFullMode()
    {
        CancelAutoClose();
        IsCompactMode = false;
        SelectedTabIndex = 0;
    }

    [RelayCommand]
    private void SwitchToConvertTab()
    {
        CancelAutoClose();
        IsCompactMode = false;
        SelectedTabIndex = 0;
    }

    [RelayCommand]
    private void SwitchToSettingsTab()
    {
        CancelAutoClose();
        IsCompactMode = false;
        SelectedTabIndex = 1;
        RefreshEnvironmentStatus();
    }

    [RelayCommand]
    private void RefreshStatus()
    {
        RefreshEnvironmentStatus();
    }

    [RelayCommand]
    private void InstallContextMenu()
    {
        try
        {
            var count = ContextMenuManager.Install(CurrentExePath, _allPresets, ContextMenuPosition);
            RefreshEnvironmentStatus();
            ContextMenuFeedback = $"Context menu installed for {count} file extensions ({ContextMenuPosition}).";
        }
        catch (Exception ex)
        {
            ContextMenuFeedback = $"Failed to install context menu: {ex.Message}";
        }
    }

    [RelayCommand]
    private void SetContextMenuPosition(string? position)
    {
        var normalized = AppSettingsStore.NormalizeContextMenuPosition(position);
        if (string.Equals(ContextMenuPosition, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        ContextMenuPosition = normalized;
        _settings = _settings with { ContextMenuPosition = normalized };

        try
        {
            _settingsStore.Save(_settings);
        }
        catch
        {
        }

        if (IsContextMenuInstalled)
        {
            try
            {
                ContextMenuManager.Install(CurrentExePath, _allPresets, normalized);
                RefreshEnvironmentStatus();
                ContextMenuFeedback = $"Context menu position updated to {normalized}.";
            }
            catch (Exception ex)
            {
                ContextMenuFeedback = $"Failed to update context menu position: {ex.Message}";
            }
        }
    }

    [RelayCommand(CanExecute = nameof(CanDownloadFfmpeg))]
    private async Task DownloadFfmpegAsync()
    {
        if (IsDownloadingFfmpeg)
        {
            return;
        }

        var cts = new CancellationTokenSource();
        var previous = Interlocked.Exchange(ref _ffmpegDownloadCts, cts);
        previous?.Dispose();

        IsDownloadingFfmpeg = true;
        FfmpegDownloadProgress = 0;
        FfmpegDownloadStatus = "Starting download...";

        var progress = new Progress<FfmpegDownloadProgress>(update =>
        {
            _dispatcher.InvokeAsync(() =>
            {
                FfmpegDownloadProgress = update.Percentage;
                FfmpegDownloadStatus = update.StatusText;
            });
        });

        try
        {
            await _ffmpegDownloader.DownloadAndInstallAsync(progress, cts.Token);
            RefreshEnvironmentStatus();
            FfmpegDownloadProgress = 100;
            FfmpegDownloadStatus = "FFmpeg installed and ready.";
        }
        catch (OperationCanceledException)
        {
            FfmpegDownloadStatus = "FFmpeg download cancelled.";
        }
        catch (Exception ex)
        {
            FfmpegDownloadStatus = $"Download failed: {ex.Message}";
        }
        finally
        {
            IsDownloadingFfmpeg = false;
            var owned = Interlocked.Exchange(ref _ffmpegDownloadCts, null);
            owned?.Dispose();
        }
    }

    [RelayCommand(CanExecute = nameof(IsDownloadingFfmpeg))]
    private void CancelFfmpegDownload()
    {
        try
        {
            _ffmpegDownloadCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    [RelayCommand(CanExecute = nameof(IsContextMenuInstalled))]
    private void RemoveContextMenu()
    {
        try
        {
            ContextMenuManager.Uninstall();
            RefreshEnvironmentStatus();
            ContextMenuFeedback = "Context menu removed.";
        }
        catch (Exception ex)
        {
            ContextMenuFeedback = $"Failed to remove context menu: {ex.Message}";
        }
    }

    [RelayCommand]
    private void OpenFfmpegFolder()
    {
        try
        {
            var binDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Forma",
                "bin");

            Directory.CreateDirectory(binDir);

            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{binDir}\"")
            {
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }

    [RelayCommand]
    private async Task OpenPresetsFileAsync()
    {
        try
        {
            if (!File.Exists(_presetStore.FilePath))
            {
                await _presetStore.LoadAsync();
            }

            Process.Start(new ProcessStartInfo(_presetStore.FilePath)
            {
                UseShellExecute = true
            });
        }
        catch
        {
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

    public void CancelAutoClose()
    {
        var cts = Interlocked.Exchange(ref _autoCloseCts, null);
        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch
            {
            }
            finally
            {
                cts.Dispose();
            }
        }

        if (_dispatcher.CheckAccess())
        {
            IsAutoClosing = false;
        }
        else
        {
            _dispatcher.InvokeAsync(() => IsAutoClosing = false);
        }
    }

    private Task EnqueueFilesAsync(IReadOnlyList<string> filePaths, ConversionPreset preset)
    {
        CancelAutoClose();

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

            if (result.Success &&
                MoveOriginalToRecycleBin &&
                !string.IsNullOrWhiteSpace(result.OutputPath))
            {
                await TrySendOriginalToRecycleBinAsync(job.InputPath, result.OutputPath);
            }

            await _dispatcher.InvokeAsync(() =>
            {
                job.OutputPath = result.OutputPath ?? job.OutputPath;
                job.ElapsedText = FormatElapsed(result.Elapsed);

                if (result.Success)
                {
                    job.RefreshOutputSize();
                    job.Status = ConversionJobStatus.Completed;
                    job.Progress = 100.0;
                    job.ErrorMessage = null;

                    if (CopyResultToClipboard &&
                        !string.IsNullOrWhiteSpace(result.OutputPath) &&
                        !_pendingClipboardOutputs.Contains(result.OutputPath, StringComparer.OrdinalIgnoreCase))
                    {
                        _pendingClipboardOutputs.Add(result.OutputPath);
                    }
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
                FlushClipboardIfQueueFinished();
                ScheduleAutoCloseIfEligible();
            });
        }
        finally
        {
            job.DisposeCts();
        }
    }

    private static Task TrySendOriginalToRecycleBinAsync(string inputPath, string outputPath) =>
        Task.Run(() =>
        {
            try
            {
                if (!File.Exists(outputPath) || !File.Exists(inputPath))
                {
                    return;
                }

                var fullInput = Path.GetFullPath(inputPath);
                var fullOutput = Path.GetFullPath(outputPath);
                if (string.Equals(fullInput, fullOutput, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(
                    inputPath,
                    Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                    Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            }
            catch
            {
            }
        });

    private void FlushClipboardIfQueueFinished()
    {
        if (HasActiveJobs)
        {
            return;
        }

        if (!CopyResultToClipboard)
        {
            _pendingClipboardOutputs.Clear();
            return;
        }

        if (_pendingClipboardOutputs.Count == 0)
        {
            return;
        }

        var dropList = new StringCollection();
        foreach (var path in _pendingClipboardOutputs)
        {
            if (File.Exists(path))
            {
                dropList.Add(path);
            }
        }

        _pendingClipboardOutputs.Clear();

        if (dropList.Count == 0)
        {
            return;
        }

        try
        {
            Clipboard.SetFileDropList(dropList);
        }
        catch
        {
        }
    }

    private void ScheduleAutoCloseIfEligible()
    {
        if (!IsAutoCloseEligible())
        {
            CancelAutoClose();
            return;
        }

        CancelAutoClose();
        var cts = new CancellationTokenSource();
        _autoCloseCts = cts;
        IsAutoClosing = true;
        _ = RunAutoCloseTimerAsync(cts, cts.Token);
    }

    private async Task RunAutoCloseTimerAsync(CancellationTokenSource ownerCts, CancellationToken ct)
    {
        try
        {
            await Task.Delay(_settings.AutoCloseDelayMs, ct);

            await _dispatcher.InvokeAsync(() =>
            {
                if (!ct.IsCancellationRequested && ReferenceEquals(_autoCloseCts, ownerCts) && IsAutoCloseEligible())
                {
                    CancelAutoClose();
                    RequestClose?.Invoke();
                }
            });
        }
        catch (OperationCanceledException)
        {
        }
    }

    private bool IsAutoCloseEligible() =>
        !_disposed &&
        IsCompactMode &&
        AutoCloseAfterContextMenu &&
        HasJobs &&
        !HasActiveJobs &&
        Jobs.All(j => j.Status == ConversionJobStatus.Completed);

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

        if (HasActiveJobs)
        {
            var activeCount = Jobs.Count(j => j.CanCancel);
            CompactStatusTitle = activeCount == 1
                ? "Converting 1 file..."
                : $"Converting {activeCount} files...";
        }
        else if (Jobs.Any(j => j.Status == ConversionJobStatus.Failed))
        {
            CompactStatusTitle = "Completed with errors";
        }
        else if (HasJobs)
        {
            CompactStatusTitle = "Conversion complete";
        }
        else
        {
            CompactStatusTitle = "Conversion Queue";
        }
    }

    private static bool DetectBuildOutputPath(string exePath) =>
        exePath.Contains(@"\bin\Release\", StringComparison.OrdinalIgnoreCase) ||
        exePath.Contains(@"\bin\Debug\", StringComparison.OrdinalIgnoreCase);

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
        CancelAutoClose();

        var downloadCts = Interlocked.Exchange(ref _ffmpegDownloadCts, null);
        if (downloadCts is not null)
        {
            try { downloadCts.Cancel(); } catch { }
            finally { downloadCts.Dispose(); }
        }

        foreach (var job in Jobs)
        {
            job.Cancel();
            job.DisposeCts();
        }

        _queueService.Dispose();
    }
}
