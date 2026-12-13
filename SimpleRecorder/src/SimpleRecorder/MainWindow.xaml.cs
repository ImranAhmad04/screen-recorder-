using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using SimpleRecorder.Models;
using SimpleRecorder.Services;
using SimpleRecorder.ViewModels;

namespace SimpleRecorder;

public partial class MainWindow : Window
{
    private static readonly Geometry PauseIconGeometry = Geometry.Parse("M0,0 L2.5,0 L2.5,11 L0,11 Z M5.5,0 L8,0 L8,11 L5.5,11 Z");
    private static readonly Geometry PlayIconGeometry = Geometry.Parse("M0,0 L9,5.5 L0,11 Z");

    private readonly MainViewModel _vm = new();
    private bool _isClosingSafely;

    public MainWindow()
    {
        InitializeComponent();
        _vm.Updated += () => Dispatcher.InvokeAsync(RefreshUi);
        _vm.SaveFolder = FileSaveService.DefaultFolder;
        SavePathTextBox.Text = _vm.SaveFolder;
        RefreshUi();
    }

    private void RefreshUi()
    {
        TimerText.Text = _vm.TimerText;
        StatusText.Text = _vm.StatusText;
        SubStatusText.Text = _vm.SubStatusText;

        RecordButton.IsEnabled = _vm.CanRecord;
        PauseButton.IsEnabled = _vm.CanPause || _vm.CanResume;
        StopButton.IsEnabled = _vm.CanStop;
        PauseLabel.Text = _vm.CanResume ? "Resume" : "Pause";
        PauseGlyph.Data = _vm.CanResume ? PlayIconGeometry : PauseIconGeometry;

        MicCheckBox.IsEnabled = _vm.CanEditSettings;
        SystemAudioCheckBox.IsEnabled = _vm.CanEditSettings;
        BrowseButton.IsEnabled = _vm.CanEditSettings;

        OpenFolderButton.Visibility = _vm.HasSavedFile ? Visibility.Visible : Visibility.Collapsed;

        if (_vm.HasSavedFile && !string.IsNullOrEmpty(_vm.LastSavedPath))
            OutputText.Text = $"Saved: {_vm.LastSavedPath}";
        else if (_vm.State == RecordingState.Error)
            OutputText.Text = string.Empty;

        StatusDot.Fill = _vm.State switch
        {
            RecordingState.Recording => new SolidColorBrush(Color.FromRgb(239, 68, 68)),
            RecordingState.Paused => new SolidColorBrush(Color.FromRgb(234, 179, 8)),
            RecordingState.Completed => new SolidColorBrush(Color.FromRgb(34, 197, 94)),
            RecordingState.Error => new SolidColorBrush(Color.FromRgb(239, 68, 68)),
            _ => new SolidColorBrush(Color.FromRgb(239, 68, 68))
        };
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void MaximizeRestoreButton_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseButton_Click(object sender, RoutedEventArgs e) =>
        Close();

    private async void RecordButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            bool mic = MicCheckBox.IsChecked == true;
            bool systemAudio = SystemAudioCheckBox.IsChecked == true;
            OutputText.Text = $"Recording to: {_vm.SaveFolder}";
            await _vm.StartRecordingAsync(mic, systemAudio);
        }
        catch (Exception ex)
        {
            OutputText.Text = string.Empty;
            MessageBox.Show(
                ex.Message,
                "Cannot Start Recording",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void PauseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.CanResume)
            _vm.Resume();
        else
            _vm.Pause();
    }

    private async void StopButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? path = await _vm.StopAndSaveAsync();
            if (!string.IsNullOrEmpty(path))
                OutputText.Text = $"Saved: {path}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                ex.Message,
                "Save Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_vm.LastSavedPath))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_vm.LastSavedPath}\"")
            {
                UseShellExecute = true
            });
        }
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Choose folder for recordings",
            InitialDirectory = _vm.SaveFolder
        };

        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            _vm.SaveFolder = dlg.FolderName;
            SavePathTextBox.Text = _vm.SaveFolder;
        }
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        if (!_isClosingSafely && _vm.CanStop)
        {
            e.Cancel = true;
            _isClosingSafely = true;
            try
            {
                await _vm.StopAndSaveAsync();
            }
            catch
            {
                // Best effort save on unexpected window close.
            }
            Close();
            return;
        }

        _vm.Dispose();
        base.OnClosing(e);
    }
}
