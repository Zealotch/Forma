using System.Windows;
using Forma.App.Services;
using Forma.App.ViewModels;
using Wpf.Ui.Appearance;

namespace Forma.App;

public partial class App : Application
{
    private SingleInstanceIpc? _ipc;
    private MainViewModel? _viewModel;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var request = CliArgumentParser.Parse(e.Args);
        _ipc = SingleInstanceIpc.TryAcquirePrimary();

        if (_ipc is null)
        {
            var payload = new IpcPayload(request.PresetId, [.. request.FilePaths], request.OpenSettings);
            await SingleInstanceIpc.SendToPrimaryAsync(payload);
            Shutdown(0);
            return;
        }

        ApplicationThemeManager.ApplySystemTheme();

        _viewModel = new MainViewModel();
        _viewModel.ApplyLaunchMode(request);

        var window = new MainWindow(_viewModel);
        _viewModel.RequestClose += () => Dispatcher.Invoke(() =>
        {
            if (window.IsLoaded)
            {
                window.Close();
            }
        });

        MainWindow = window;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        window.Show();

        _ipc.StartListening(payload =>
            Dispatcher.InvokeAsync(async () =>
            {
                window.BringToForeground();
                await _viewModel.HandleIncomingIpcAsync(payload);
            }).Task.Unwrap());

        await _viewModel.InitializeAsync();

        if (request.HasFiles)
        {
            await _viewModel.HandleIncomingRequestAsync(request.PresetId, request.FilePaths);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _viewModel?.Dispose();
        _ipc?.Dispose();
        base.OnExit(e);
    }
}
