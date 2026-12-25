using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using Forma.Core.Models;

namespace Forma.App.ViewModels;

/// <summary>ViewModel untuk satu pekerjaan konversi di antrean.</summary>
public sealed partial class ConversionJobItemViewModel : ObservableObject
{
    private CancellationTokenSource? _cts;

    public string FileName { get; }
    public string InputPath { get; }
    public string PresetName { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpenOutput))]
    public partial string? OutputPath { get; set; }

    [ObservableProperty]
    public partial double Progress { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCancel))]
    [NotifyPropertyChangedFor(nameof(CanOpenOutput))]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial ConversionJobStatus Status { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorMessage { get; set; }

    [ObservableProperty]
    public partial string ElapsedText { get; set; }

    public bool CanCancel => Status is ConversionJobStatus.Pending or ConversionJobStatus.Running;

    public bool CanOpenOutput => Status == ConversionJobStatus.Completed && !string.IsNullOrWhiteSpace(OutputPath);

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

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
    {
        InputPath = inputPath;
        FileName = Path.GetFileName(inputPath);
        PresetName = presetName;
        Status = ConversionJobStatus.Pending;
        ElapsedText = string.Empty;
        _cts = new CancellationTokenSource();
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
}
