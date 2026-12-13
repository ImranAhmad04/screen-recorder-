using System.IO;
using System.Windows.Threading;
using SimpleRecorder.Models;
using SimpleRecorder.Services;

namespace SimpleRecorder.ViewModels;

public sealed class MainViewModel : IDisposable
{
    private readonly RecordingService _recorder = new();
    private readonly DispatcherTimer _uiTimer;
    private RecordingState _state = RecordingState.Idle;

    public RecordingState State => _state;
    public string TimerText => _recorder.Elapsed.ToString(@"hh\:mm\:ss");

    public string StatusText => _state switch
    {
        RecordingState.Idle => "Idle",
        RecordingState.Recording => "Recording",
        RecordingState.Paused => "Paused",
        RecordingState.Stopping => "Stopping",
        RecordingState.Saving => "Saving…",
        RecordingState.Completed => "Saved",
        RecordingState.Error => "Error",
        _ => string.Empty
    };

    public string SubStatusText => _state switch
    {
        RecordingState.Recording => string.IsNullOrEmpty(WarningMessage)
            ? "Capturing primary display"
            : $"Capturing ({WarningMessage})",
        RecordingState.Paused => "Paused — timer frozen",
        RecordingState.Stopping => "Stopping capture…",
        RecordingState.Saving => "Finalizing MP4 video…",
        RecordingState.Completed => "Recording saved successfully",
        RecordingState.Error => string.IsNullOrEmpty(ErrorMessage) ? "Recording error" : ErrorMessage,
        _ => "Ready to record"
    };

    public bool CanRecord => _state is RecordingState.Idle or RecordingState.Completed or RecordingState.Error;
    public bool CanPause => _state == RecordingState.Recording;
    public bool CanResume => _state == RecordingState.Paused;
    public bool CanStop => _state is RecordingState.Recording or RecordingState.Paused;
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
            _state = _recorder.State;
            Updated?.Invoke();
        };

        _recorder.RuntimeError += async msg =>
        {
            ErrorMessage = msg;
            _uiTimer.Stop();
            try
            {
                if (_recorder.State is RecordingState.Recording or RecordingState.Paused)
                    await StopAndSaveAsync();
            }
            catch
            {
                // Keep original runtime error message.
            }
            _state = RecordingState.Error;
            Updated?.Invoke();
        };
    }

    public void StartRecording(bool mic, bool systemAudio)
    {
        if (!CanRecord) return;

        ErrorMessage = null;
        WarningMessage = null;
        LastSavedPath = null;

        if (!FileSaveService.HasEnoughSpace(SaveFolder))
            throw new InvalidOperationException("Insufficient disk space (need at least 500 MB free).");

        string path = FileSaveService.GeneratePath(SaveFolder);

        try
        {
            _recorder.Start(path, mic, systemAudio, fps: 30);
            WarningMessage = _recorder.WarningMessage;
            _state = RecordingState.Recording;
            _uiTimer.Start();
            Updated?.Invoke();
        }
        catch (Exception ex)
        {
            _uiTimer.Stop();
            ErrorMessage = ex.Message;
            _state = RecordingState.Error;
            Updated?.Invoke();
            throw;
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
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                LastSavedPath = path;
                _state = RecordingState.Completed;
            }
            else
            {
                throw new IOException("The output MP4 file was not created.");
            }
            Updated?.Invoke();
            return path;
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            _state = RecordingState.Error;
            Updated?.Invoke();
            throw;
        }
    }

    public void Dispose()
    {
        _uiTimer.Stop();
        _recorder.Dispose();
    }
}
