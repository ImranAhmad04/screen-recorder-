using System.Runtime.InteropServices;
using SimpleRecorder.Helpers;
using Vortice.Direct3D11;
using Vortice.MediaFoundation;

namespace SimpleRecorder.Services;

public sealed class MediaFoundationEncoder : IDisposable
{
    private IMFDXGIDeviceManager? _dxgiManager;
    private IMFSinkWriter? _writer;
    private readonly object _writeLock = new();
    private int _videoStreamIndex = -1;
    private int _audioStreamIndex = -1;
    private bool _hasAudio;
    private int _audioSampleRate = 48000;
    private int _audioChannels = 2;
    private bool _finalized;

    public void Initialize(
        string outputPath,
        ID3D11Device d3dDevice,
        int width,
        int height,
        int fps,
        bool hasAudio,
        int audioSampleRate = 48000,
        int audioChannels = 2)
    {
        MfInterop.EnsureMfStarted();
        _audioSampleRate = audioSampleRate;
        _audioChannels = audioChannels;
        _finalized = false;

        _dxgiManager = MediaFactory.MFCreateDXGIDeviceManager();
        _dxgiManager.ResetDevice(d3dDevice).CheckError();

        using var attributes = MediaFactory.MFCreateAttributes(5);
        attributes.Set(SinkWriterAttributeKeys.ReadwriteEnableHardwareTransforms, 1u);
        attributes.Set(SinkWriterAttributeKeys.LowLatency, 1u);
        attributes.Set(SinkWriterAttributeKeys.DisableThrottling, 1u);
        attributes.Set(SinkWriterAttributeKeys.D3DManager, _dxgiManager);
        attributes.Set(TranscodeAttributeKeys.TranscodeContainertype, TranscodeContainerTypeGuids.Mpeg4);

        _writer = MediaFactory.MFCreateSinkWriterFromURL(outputPath, null!, attributes);

        using var videoOut = MediaFactory.MFCreateMediaType();
        videoOut.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
        videoOut.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.H264);
        videoOut.Set(MediaTypeAttributeKeys.AvgBitrate, 8_000_000u);
        videoOut.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive);
        videoOut.Set(MediaTypeAttributeKeys.FrameSize, MfInterop.Pack(width, height));
        videoOut.Set(MediaTypeAttributeKeys.FrameRate, MfInterop.Pack(fps, 1));
        videoOut.Set(MediaTypeAttributeKeys.PixelAspectRatio, MfInterop.Pack(1, 1));
        _videoStreamIndex = _writer.AddStream(videoOut);

        using var videoIn = MediaFactory.MFCreateMediaType();
        videoIn.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Video);
        videoIn.Set(MediaTypeAttributeKeys.Subtype, VideoFormatGuids.Argb32);
        videoIn.Set(MediaTypeAttributeKeys.InterlaceMode, (uint)VideoInterlaceMode.Progressive);
        videoIn.Set(MediaTypeAttributeKeys.FrameSize, MfInterop.Pack(width, height));
        videoIn.Set(MediaTypeAttributeKeys.FrameRate, MfInterop.Pack(fps, 1));
        videoIn.Set(MediaTypeAttributeKeys.PixelAspectRatio, MfInterop.Pack(1, 1));
        _writer.SetInputMediaType(_videoStreamIndex, videoIn, null!);

        if (hasAudio)
        {
            using var audioOut = MediaFactory.MFCreateMediaType();
            audioOut.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Audio);
            audioOut.Set(MediaTypeAttributeKeys.Subtype, AudioFormatGuids.Aac);
            audioOut.Set(MediaTypeAttributeKeys.AudioBitsPerSample, 16u);
            audioOut.Set(MediaTypeAttributeKeys.AudioSamplesPerSecond, (uint)audioSampleRate);
            audioOut.Set(MediaTypeAttributeKeys.AudioNumChannels, (uint)audioChannels);
            // MF AAC encoder expects bytes/sec: 24000 bytes/sec = 192 kbps.
            audioOut.Set(MediaTypeAttributeKeys.AudioAvgBytesPerSecond, 24_000u);
            _audioStreamIndex = _writer.AddStream(audioOut);

            uint blockAlign = (uint)(audioChannels * 2);
            uint pcmBytesPerSec = (uint)(audioSampleRate * blockAlign);

            using var audioIn = MediaFactory.MFCreateMediaType();
            audioIn.Set(MediaTypeAttributeKeys.MajorType, MediaTypeGuids.Audio);
            audioIn.Set(MediaTypeAttributeKeys.Subtype, AudioFormatGuids.Pcm);
            audioIn.Set(MediaTypeAttributeKeys.AudioBitsPerSample, 16u);
            audioIn.Set(MediaTypeAttributeKeys.AudioSamplesPerSecond, (uint)audioSampleRate);
            audioIn.Set(MediaTypeAttributeKeys.AudioNumChannels, (uint)audioChannels);
            audioIn.Set(MediaTypeAttributeKeys.AudioBlockAlignment, blockAlign);
            audioIn.Set(MediaTypeAttributeKeys.AudioAvgBytesPerSecond, pcmBytesPerSec);
            _writer.SetInputMediaType(_audioStreamIndex, audioIn, null!);

            _hasAudio = true;
        }

        _writer.BeginWriting();
    }

    public void WriteVideoSample(IMFSample sample)
    {
        lock (_writeLock)
        {
            if (_writer == null || _finalized) return;
            _writer.WriteSample(_videoStreamIndex, sample);
        }
    }

    public void WriteAudioSamples(byte[] pcm16, int byteCount, long timestamp100ns)
    {
        if (!_hasAudio) return;

        lock (_writeLock)
        {
            if (_writer == null || _finalized) return;

            using var sample = MediaFactory.MFCreateSample();
            using var buffer = MediaFactory.MFCreateMemoryBuffer((uint)byteCount);
            IntPtr ptr = buffer.Lock(out _, out _);
            Marshal.Copy(pcm16, 0, ptr, byteCount);
            buffer.Unlock();
            buffer.CurrentLength = (uint)byteCount;

            sample.AddBuffer(buffer);
            sample.SampleTime = timestamp100ns;
            sample.SampleDuration = (long)byteCount * 10_000_000L / (_audioSampleRate * _audioChannels * 2L);

            _writer.WriteSample(_audioStreamIndex, sample);
        }
    }

    public void Complete()
    {
        lock (_writeLock)
        {
            if (_writer == null || _finalized) return;
            _finalized = true;
            _writer.Finalize();
        }
    }

    public void Dispose()
    {
        lock (_writeLock)
        {
            _writer?.Dispose();
            _writer = null;
            _dxgiManager?.Dispose();
            _dxgiManager = null;
        }
    }
}
