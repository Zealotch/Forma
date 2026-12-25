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
    }

    /// <summary>Memulihkan dan membawa jendela utama ke depan saat dipanggil ulang via IPC.</summary>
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
        var key = active ? "SystemAccentColorPrimaryBrush" : "ControlStrokeColorDefaultBrush";
        if (TryFindResource(key) is Brush brush)
        {
            DropZoneBorder.BorderBrush = brush;
        }
    }
}
