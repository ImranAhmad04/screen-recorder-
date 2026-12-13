using System.IO;
using System.Windows;
using System.Windows.Threading;
using SimpleRecorder.Models;
using SimpleRecorder.Services;

namespace SimpleRecorder.ViewModels;

public sealed class MainViewModel : IDisposable
{
    private readonly RecordingService _recorder = new();
    private readonly DispatcherTimer _uiTimer;
    private RecordingState _state = RecordingState.Idle;
    private bool _isStarting;

    public RecordingState State => _state;
    public string TimerText => _recorder.Elapsed.ToString(@"hh\:mm\:ss");

    public string StatusText => _isStarting
        ? "Starting Recording"
        : _state switch
        {
            RecordingState.Idle => "Recording Ready",
            RecordingState.Recording => "Recording Active",
            RecordingState.Paused => "Recording Paused",
            RecordingState.Stopping => "Stopping",
            RecordingState.Saving => "Saving MP4…",
            RecordingState.Completed => "Recording Saved",
            RecordingState.Error => "Recording Error",
            _ => string.Empty
        };

    public string SubStatusText => _isStarting
        ? "Initializing display and audio capture…"
        : _state switch
        {
            RecordingState.Recording => string.IsNullOrEmpty(WarningMessage)
                ? "Recording primary display"
                : $"Recording ({WarningMessage})",
            RecordingState.Paused => "Recording paused",
            RecordingState.Stopping => "Stopping capture…",
            RecordingState.Saving => "Finalizing MP4 file…",
            RecordingState.Completed => "Saved successfully",
            RecordingState.Error => string.IsNullOrEmpty(ErrorMessage) ? "Recording error" : ErrorMessage,
            _ => "Ready to record"
        };

    public bool CanRecord => !_isStarting && _state is RecordingState.Idle or RecordingState.Completed or RecordingState.Error;
    public bool CanPause => !_isStarting && _state == RecordingState.Recording;
    public bool CanResume => !_isStarting && _state == RecordingState.Paused;
    public bool CanStop => !_isStarting && _state is RecordingState.Recording or RecordingState.Paused;
    public bool CanEditSettings => CanRecord;

    public string SaveFolder { get; set; } = FileSaveService.DefaultFolder;
    public string? LastSavedPath { get; private set; }
    public string? WarningMessage { get; private set; }
    public string? ErrorMessage { get; private set; }
    public bool HasSavedFile => _state == RecordingState.Completed && !string.IsNullOrEmpty(LastSavedPath);

    public event Action? Updated;

    public MainViewModel()
    {
        _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _uiTimer.Tick += (_, _) => Updated?.Invoke();

        _recorder.StateChanged += () =>
        {
            DispatchToUi(() =>
            {
                _state = _recorder.State;
                Updated?.Invoke();
            });
        };

        _recorder.RuntimeError += msg =>
        {
            DispatchToUi(async () =>
            {
                if (_state == RecordingState.Error) return;

                string clean = CleanErrorMessage(msg);
                ErrorMessage = clean;
                _uiTimer.Stop();
                try
                {
                    if (_recorder.State is RecordingState.Recording or RecordingState.Paused)
                    {
                        await Task.Run(() => _recorder.StopAndSave());
                    }
                }
                catch
                {
                    // Preserve the original runtime error message.
                }
                _state = RecordingState.Error;
                Updated?.Invoke();
            });
        };
    }

    public async Task StartRecordingAsync(bool mic, bool systemAudio)
    {
        if (!CanRecord) return;

        ErrorMessage = null;
        WarningMessage = null;
        LastSavedPath = null;

        if (!FileSaveService.HasEnoughSpace(SaveFolder))
            throw new InvalidOperationException("Insufficient disk space (need at least 500 MB free).");

        string path = FileSaveService.GeneratePath(SaveFolder);

        _isStarting = true;
        Updated?.Invoke();

        try
        {
            await _recorder.StartAsync(path, mic, systemAudio, fps: 30);
            WarningMessage = _recorder.WarningMessage;
            _state = RecordingState.Recording;
            _uiTimer.Start();
        }
        catch (Exception ex)
        {
            _uiTimer.Stop();
            ErrorMessage = CleanErrorMessage(ex.Message);
            _state = RecordingState.Error;
            throw new InvalidOperationException(ErrorMessage, ex);
        }
        finally
        {
            _isStarting = false;
            Updated?.Invoke();
        }
    }

    public void Pause()
    {
        if (!CanPause) return;
        _recorder.Pause();
        _state = RecordingState.Paused;
        Updated?.Invoke();
    }

    public void Resume()
    {
        if (!CanResume) return;
        _recorder.Resume();
        _state = RecordingState.Recording;
        Updated?.Invoke();
    }

    public async Task<string?> StopAndSaveAsync()
    {
        if (!CanStop) return null;

        _uiTimer.Stop();
        _state = RecordingState.Stopping;
        Updated?.Invoke();

        try
        {
            string? path = await Task.Run(() => _recorder.StopAndSave());
            if (!string.IsNullOrEmpty(path) && File.Exists(path) && new FileInfo(path).Length > 0)
            {
                LastSavedPath = path;
                _state = RecordingState.Completed;
            }
            else
            {
                throw new IOException("The output MP4 file was not created or is empty.");
            }
            Updated?.Invoke();
            return path;
        }
        catch (Exception ex)
        {
            ErrorMessage = CleanErrorMessage(ex.Message);
            _state = RecordingState.Error;
            Updated?.Invoke();
            throw;
        }
    }

    private static string CleanErrorMessage(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return "Recording failed.";

        var distinctLines = raw
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal);

        return string.Join(" ", distinctLines);
    }

    private static void DispatchToUi(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.CheckAccess())
            action();
        else
            dispatcher.InvokeAsync(action);
    }

    public void Dispose()
    {
        _uiTimer.Stop();
        _recorder.Dispose();
    }
}
