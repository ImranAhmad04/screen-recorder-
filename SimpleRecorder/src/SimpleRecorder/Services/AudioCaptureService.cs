using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace SimpleRecorder.Services;

public sealed class AudioCaptureService : IDisposable
{
    private WasapiCapture? _micCapture;
    private WasapiLoopbackCapture? _systemCapture;
    private BufferedWaveProvider? _micBuffer;
    private BufferedWaveProvider? _systemBuffer;
    private readonly AudioMixer _mixer;
    private volatile bool _isPaused;

    public WaveFormat OutputFormat { get; }
    public AudioMixer Mixer => _mixer;
    public bool HasAudio => _micCapture != null || _systemCapture != null;
    public string? WarningMessage { get; private set; }

    public event Action<string>? WarningOccurred;

    public AudioCaptureService(bool micEnabled, bool systemAudioEnabled)
    {
        OutputFormat = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        _mixer = new AudioMixer(OutputFormat);

        var warnings = new List<string>();

        if (systemAudioEnabled && !TryInitSystemAudio())
            warnings.Add("System audio device unavailable");

        if (micEnabled && !TryInitMicrophone())
            warnings.Add("Microphone unavailable or access denied");

        if (warnings.Count > 0)
            WarningMessage = string.Join("; ", warnings) + ".";
    }

    private bool TryInitSystemAudio()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            _systemCapture = new WasapiLoopbackCapture(device);
            _systemBuffer = new BufferedWaveProvider(_systemCapture.WaveFormat)
            {
                DiscardOnBufferOverflow = true,
                ReadFully = true,
                BufferDuration = TimeSpan.FromMilliseconds(500)
            };

            _systemCapture.DataAvailable += (_, e) =>
            {
                if (!_isPaused && e.BytesRecorded > 0)
                    _systemBuffer.AddSamples(e.Buffer, 0, e.BytesRecorded);
            };
            _systemCapture.RecordingStopped += (_, e) =>
            {
                if (e.Exception != null)
                    WarningOccurred?.Invoke("System audio device disconnected during recording.");
            };

            _mixer.AddSource(_systemBuffer.ToSampleProvider());
            return true;
        }
        catch
        {
            _systemCapture?.Dispose();
            _systemCapture = null;
            _systemBuffer = null;
            return false;
        }
    }

    private bool TryInitMicrophone()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
            _micCapture = new WasapiCapture(device);
            _micBuffer = new BufferedWaveProvider(_micCapture.WaveFormat)
            {
                DiscardOnBufferOverflow = true,
                ReadFully = true,
                BufferDuration = TimeSpan.FromMilliseconds(500)
            };

            _micCapture.DataAvailable += (_, e) =>
            {
                if (!_isPaused && e.BytesRecorded > 0)
                    _micBuffer.AddSamples(e.Buffer, 0, e.BytesRecorded);
            };
            _micCapture.RecordingStopped += (_, e) =>
            {
                if (e.Exception != null)
                    WarningOccurred?.Invoke("Microphone disconnected during recording.");
            };

            _mixer.AddSource(_micBuffer.ToSampleProvider());
            return true;
        }
        catch
        {
            _micCapture?.Dispose();
            _micCapture = null;
            _micBuffer = null;
            return false;
        }
    }

    public void Start()
    {
        _isPaused = false;
        ClearBuffers();
        _systemCapture?.StartRecording();
        _micCapture?.StartRecording();
    }

    public void Pause()
    {
        _isPaused = true;
        ClearBuffers();
    }

    public void Resume()
    {
        ClearBuffers();
        _isPaused = false;
    }

    public void Stop()
    {
        _isPaused = true;
        try { _systemCapture?.StopRecording(); } catch { }
        try { _micCapture?.StopRecording(); } catch { }
        ClearBuffers();
    }

    private void ClearBuffers()
    {
        _systemBuffer?.ClearBuffer();
        _micBuffer?.ClearBuffer();
    }

    public void Dispose()
    {
        Stop();
        _systemCapture?.Dispose();
        _micCapture?.Dispose();
        _systemCapture = null;
        _micCapture = null;
    }
}
