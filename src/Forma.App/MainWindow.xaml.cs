using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using Forma.App.ViewModels;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace Forma.App;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;

    public MainWindow(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = _viewModel;

        InitializeComponent();

        SystemThemeWatcher.Watch(this);
        WindowBackdropType = Environment.OSVersion.Version.Build >= 22000
            ? WindowBackdropType.Mica
            : WindowBackdropType.None;

        ApplyWindowMode(_viewModel.IsCompactMode);
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    public void BringToForeground()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Show();
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    protected override void OnClosed(EventArgs e)
    {
        _viewModel.CancelAutoClose();
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        base.OnClosed(e);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsCompactMode))
        {
            ApplyWindowMode(_viewModel.IsCompactMode);
        }
    }

    private void ApplyWindowMode(bool isCompact)
    {
        if (isCompact)
        {
            MinWidth = 380;
            MinHeight = 185;
            Width = 460;
            Height = 270;
        }
        else
        {
            MinWidth = 600;
            MinHeight = 430;
            if (Width < 740)
            {
                Width = 740;
            }

            if (Height < 510)
            {
                Height = 510;
            }
        }
    }

    private void OnFileDragOver(object sender, DragEventArgs e)
    {
        var hasValidFiles = ExtractValidFiles(e.Data).Count > 0;
        e.Effects = hasValidFiles ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        SetDropHighlight(hasValidFiles);
    }

    private void OnFileDragLeave(object sender, DragEventArgs e)
    {
        SetDropHighlight(false);
    }

    private void OnFileDrop(object sender, DragEventArgs e)
    {
        SetDropHighlight(false);

        var validFiles = ExtractValidFiles(e.Data);
        if (validFiles.Count > 0)
        {
            _viewModel.AddStagedFiles(validFiles);
            e.Handled = true;
        }
    }

    private static List<string> ExtractValidFiles(IDataObject data)
    {
        var result = new List<string>();
        try
        {
            if (data.GetDataPresent(DataFormats.FileDrop) &&
                data.GetData(DataFormats.FileDrop) is string[] paths)
            {
                foreach (var path in paths)
                {
                    if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                    {
                        result.Add(path);
                    }
                }
            }
        }
        catch
        {
        }

        return result;
    }

    private void SetDropHighlight(bool active)
    {
        var strokeKey = active ? "SystemAccentColorPrimaryBrush" : "ControlStrokeColorDefaultBrush";
        if (TryFindResource(strokeKey) is Brush strokeBrush)
        {
            DropZoneDashedRect.Stroke = strokeBrush;
        }

        DropZoneDashedRect.StrokeThickness = active ? 2.0 : 1.5;

        var fillKey = active ? "DropHighlightFillBrush" : "CardBackgroundFillColorDefaultBrush";
        if (TryFindResource(fillKey) is Brush fillBrush)
        {
            DropZoneSurface.Background = fillBrush;
        }
    }
}
