using System.Windows;
using SimpleRecorder.Helpers;

namespace SimpleRecorder;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(
                $"An unexpected error occurred:\n{args.Exception.Message}",
                "Simple Recorder",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            args.Handled = true;
        };

        MfInterop.EnsureMfStarted();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        MfInterop.ShutdownMf();
        base.OnExit(e);
    }
}
