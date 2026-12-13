using System.Diagnostics;
using System.IO;
using SimpleRecorder.Models;
using Vortice.Direct3D11;

namespace SimpleRecorder.Services;

public sealed class RecordingService : IDisposable
{
    private ScreenCaptureService? _screen;
    private AudioCaptureService? _audio;
    private MediaFoundationEncoder? _encoder;
    private Thread? _audioThread;
    private volatile bool _audioRunning;
    private volatile bool _isPaused;
    private int _errorSignaled;
    private int _fps = 30;

    private readonly object _clockLock = new();
    private long _sessionStartTicks;
    private long _pauseStartTicks;
    private long _accumulatedPausedTicks;

    public RecordingState State { get; private set; } = RecordingState.Idle;
    public string OutputPath { get; private set; } = string.Empty;
    public string? WarningMessage { get; private set; }

    public TimeSpan Elapsed
    {
        get
        {
            lock (_clockLock)
            {
                if (_sessionStartTicks == 0)
                    return TimeSpan.Zero;

                long activeTicks = GetActiveTicksLocked();
                return TimeSpan.FromTicks(activeTicks * 10_000_000L / Stopwatch.Frequency);
            }
        }
    }

    public event Action? StateChanged;
    public event Action<string>? RuntimeError;

    public Task StartAsync(string outputPath, bool mic, bool systemAudio, int fps = 30)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var starter = new Thread(() =>
        {
            try
            {
                StartInternal(outputPath, mic, systemAudio, fps);
                tcs.SetResult();
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "SimpleRecorder.StartMta"
        };
        starter.SetApartmentState(ApartmentState.MTA);
        starter.Start();
        return tcs.Task;
    }

    private void StartInternal(string outputPath, bool mic, bool systemAudio, int fps)
    {
        if (State is not (RecordingState.Idle or RecordingState.Completed or RecordingState.Error))
            throw new InvalidOperationException("Recorder is currently busy.");

        CleanupSession();
        OutputPath = outputPath;
        WarningMessage = null;
        _fps = fps;
        Interlocked.Exchange(ref _errorSignaled, 0);

        try
        {
            _screen = new ScreenCaptureService(GetActiveMfTime100ns);
            _screen.InitializePrimaryDisplay();
            _screen.ErrorOccurred += RaiseRuntimeError;

            _audio = new AudioCaptureService(mic, systemAudio);
            WarningMessage = _audio.WarningMessage;
            _audio.WarningOccurred += msg => WarningMessage = msg;

            _encoder = new MediaFoundationEncoder();
            _encoder.EncodingError += RaiseRuntimeError;
            _encoder.Initialize(
                outputPath,
                _screen.D3DDevice,
                _screen.Width,
                _screen.Height,
                fps,
                _audio.HasAudio);

            _screen.FrameTextureReady += OnVideoFrameReady;

            lock (_clockLock)
            {
                _sessionStartTicks = Stopwatch.GetTimestamp();
                _pauseStartTicks = 0;
                _accumulatedPausedTicks = 0;
                _isPaused = false;
            }

            if (_audio.HasAudio)
            {
                _audio.Start();
                _audioRunning = true;
                _audioThread = new Thread(AudioLoop)
                {
                    IsBackground = true,
                    Name = "SimpleRecorder.AudioLoop"
                };
                _audioThread.SetApartmentState(ApartmentState.MTA);
                _audioThread.Start();
            }

            _screen.Start();
            SetState(RecordingState.Recording);
        }
        catch
        {
            CleanupSession();
            TryDeleteEmptyFile(outputPath);
            SetState(RecordingState.Error);
            throw;
        }
    }

    private void OnVideoFrameReady(ID3D11Texture2D frameTexture, long timestamp100ns)
    {
        var encoder = _encoder;
        if (encoder == null)
        {
            frameTexture.Dispose();
            return;
        }

        long frameDuration = 10_000_000L / Math.Max(1, _fps);
        encoder.WriteVideoFrame(frameTexture, timestamp100ns, frameDuration);
    }

    private void RaiseRuntimeError(string message)
    {
        if (Interlocked.Exchange(ref _errorSignaled, 1) == 0)
        {
            RuntimeError?.Invoke(message);
        }
    }

    private void AudioLoop()
    {
        // 20 ms chunks @ 48 kHz stereo = 960 frames = 1920 floats = 3840 bytes PCM16
        const int framesPerChunk = 960;
        const int floatsPerChunk = framesPerChunk * 2;
        var buffer = new float[floatsPerChunk];
        var pcm16 = new byte[floatsPerChunk * 2];
        long framesWritten = 0;

        while (_audioRunning && _audio != null)
        {
            if (_isPaused)
            {
                Thread.Sleep(10);
                continue;
            }

            long activeMfTime = GetActiveMfTime100ns();
            long targetFrames = activeMfTime * 48000L / 10_000_000L;

            if (framesWritten + framesPerChunk > targetFrames)
            {
                Thread.Sleep(5);
                continue;
            }

            int read = _audio.Mixer.Read(buffer, 0, floatsPerChunk);
            if (read <= 0)
            {
                Thread.Sleep(5);
                continue;
            }

            for (int i = 0; i < read; i++)
            {
                short sample = (short)(Math.Clamp(buffer[i], -1f, 1f) * short.MaxValue);
                pcm16[i * 2] = (byte)(sample & 0xFF);
                pcm16[i * 2 + 1] = (byte)((sample >> 8) & 0xFF);
            }

            int bytes = read * 2;
            long timestamp100ns = framesWritten * 10_000_000L / 48000L;

            try
            {
                _encoder?.WriteAudioSamples(pcm16, bytes, timestamp100ns);
            }
            catch (Exception ex)
            {
                RaiseRuntimeError($"Audio encoding error: {ex.Message}");
                break;
            }

            framesWritten += read / 2;
        }
    }

    public void Pause()
    {
        if (State != RecordingState.Recording) return;

        lock (_clockLock)
        {
            if (_isPaused) return;
            _isPaused = true;
            _pauseStartTicks = Stopwatch.GetTimestamp();
        }

        _screen?.Pause();
        _audio?.Pause();
        SetState(RecordingState.Paused);
    }

    public void Resume()
    {
        if (State != RecordingState.Paused) return;

        lock (_clockLock)
        {
            if (!_isPaused) return;
            _accumulatedPausedTicks += Stopwatch.GetTimestamp() - _pauseStartTicks;
            _pauseStartTicks = 0;
            _isPaused = false;
        }

        _audio?.Resume();
        _screen?.Resume();
        SetState(RecordingState.Recording);
    }

    public string? StopAndSave()
    {
        if (State is not (RecordingState.Recording or RecordingState.Paused))
            return null;

        if (State == RecordingState.Paused)
        {
            lock (_clockLock)
            {
                _accumulatedPausedTicks += Stopwatch.GetTimestamp() - _pauseStartTicks;
                _pauseStartTicks = 0;
            }
        }

        SetState(RecordingState.Stopping);

        _audioRunning = false;
        _isPaused = true;
        _audioThread?.Join(2000);
        _audioThread = null;

        // Give Windows Graphics Capture a brief moment if the user stopped within milliseconds.
        if (_encoder != null && _encoder.VideoFramesWritten == 0)
        {
            var waitStart = Stopwatch.GetTimestamp();
            long maxWait = Stopwatch.Frequency / 3;
            while (_encoder.VideoFramesWritten == 0 && Stopwatch.GetTimestamp() - waitStart < maxWait)
            {
                Thread.Sleep(15);
            }
        }

        _audio?.Stop();
        _screen?.Stop();

        SetState(RecordingState.Saving);
        try
        {
            _encoder?.Complete();
            SetState(RecordingState.Completed);
            return OutputPath;
        }
        catch (Exception ex)
        {
            TryDeleteEmptyFile(OutputPath);
            SetState(RecordingState.Error);
            throw new InvalidOperationException($"Failed to save MP4 recording (0x{ex.HResult:X8}): {ex.Message}", ex);
        }
        finally
        {
            CleanupSession();
        }
    }

    private static void TryDeleteEmptyFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            var info = new FileInfo(path);
            if (info.Exists && info.Length == 0)
                info.Delete();
        }
        catch
        {
            // Ignore cleanup failure.
        }
    }

    private long GetActiveMfTime100ns()
    {
        lock (_clockLock)
        {
            long activeTicks = GetActiveTicksLocked();
            return activeTicks * 10_000_000L / Stopwatch.Frequency;
        }
    }

    private long GetActiveTicksLocked()
    {
        if (_sessionStartTicks == 0) return 0;
        long effectiveNow = _isPaused ? _pauseStartTicks : Stopwatch.GetTimestamp();
        return Math.Max(0, effectiveNow - _sessionStartTicks - _accumulatedPausedTicks);
    }

    private void SetState(RecordingState state)
    {
        State = state;
        StateChanged?.Invoke();
    }

    private void CleanupSession()
    {
        _audioRunning = false;
        _audioThread?.Join(1000);
        _audioThread = null;

        _screen?.Dispose();
        _screen = null;

        _audio?.Dispose();
        _audio = null;

        _encoder?.Dispose();
        _encoder = null;
    }

    public void Dispose()
    {
        CleanupSession();
    }
}
