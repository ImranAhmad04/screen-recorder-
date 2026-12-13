using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using SimpleRecorder.Helpers;
using Vortice.Direct3D11;

namespace SimpleRecorder.Services;

public sealed class MediaFoundationEncoder : IDisposable
{
    private readonly BlockingCollection<Action> _workQueue = new();
    private readonly Thread _workerThread;
    private readonly ManualResetEventSlim _workerFinished = new(false);

    private IMFDXGIDeviceManager? _dxgiManager;
    private IMFSinkWriter? _writer;
    private uint _videoStreamIndex;
    private uint _audioStreamIndex;
    private bool _hasAudio;
    private int _audioSampleRate = 48000;
    private int _audioChannels = 2;
    private bool _finalized;
    private volatile bool _disposed;
    private int _pendingVideoFrames;

    public event Action<string>? EncodingError;

    public MediaFoundationEncoder()
    {
        _workerThread = new Thread(WorkerLoop)
        {
            IsBackground = true,
            Name = "SimpleRecorder.MfEncoder"
        };
        // Media Foundation COM objects and WinRT D3D sharing require MTA, never the WPF STA UI thread.
        _workerThread.SetApartmentState(ApartmentState.MTA);
        _workerThread.Start();
    }

    private void WorkerLoop()
    {
        try
        {
            foreach (var action in _workQueue.GetConsumingEnumerable())
            {
                action();
            }
        }
        finally
        {
            CleanupNative();
            _workerFinished.Set();
        }
    }

    private void RunSync(Action action)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(MediaFoundationEncoder));

        Exception? captured = null;
        using var done = new ManualResetEventSlim(false);
        _workQueue.Add(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
            finally
            {
                done.Set();
            }
        });
        done.Wait();

        if (captured != null)
            throw captured;
    }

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
        RunSync(() => InitializeOnWorker(
            outputPath,
            d3dDevice,
            width,
            height,
            fps,
            hasAudio,
            audioSampleRate,
            audioChannels));
    }

    private void InitializeOnWorker(
        string outputPath,
        ID3D11Device d3dDevice,
        int width,
        int height,
        int fps,
        bool hasAudio,
        int audioSampleRate,
        int audioChannels)
    {
        MfInterop.EnsureMfStarted();
        _audioSampleRate = audioSampleRate;
        _audioChannels = audioChannels;
        _finalized = false;

        IMFAttributes? attributes = null;
        IMFMediaType? videoOut = null;
        IMFMediaType? videoIn = null;
        IMFMediaType? audioOut = null;
        IMFMediaType? audioIn = null;

        try
        {
            Marshal.ThrowExceptionForHR(
                MfInterop.MFCreateDXGIDeviceManager(out uint resetToken, out _dxgiManager));
            Marshal.ThrowExceptionForHR(
                _dxgiManager.ResetDevice(d3dDevice.NativePointer, resetToken));

            Marshal.ThrowExceptionForHR(MfInterop.MFCreateAttributes(out attributes, 5));

            var keyHw = MfInterop.MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS;
            var keyLowLat = MfInterop.MF_LOW_LATENCY;
            var keyNoThrottle = MfInterop.MF_SINK_WRITER_DISABLE_THROTTLING;
            var keyD3d = MfInterop.MF_SINK_WRITER_D3D_MANAGER;
            var keyContainer = MfInterop.MF_TRANSCODE_CONTAINERTYPE;
            var mp4Guid = MfInterop.MFTranscodeContainerType_MPEG4;

            Marshal.ThrowExceptionForHR(attributes.SetUINT32(ref keyHw, 1));
            Marshal.ThrowExceptionForHR(attributes.SetUINT32(ref keyLowLat, 1));
            Marshal.ThrowExceptionForHR(attributes.SetUINT32(ref keyNoThrottle, 1));
            Marshal.ThrowExceptionForHR(attributes.SetUnknown(ref keyD3d, _dxgiManager));
            Marshal.ThrowExceptionForHR(attributes.SetGUID(ref keyContainer, ref mp4Guid));

            Marshal.ThrowExceptionForHR(
                MfInterop.MFCreateSinkWriterFromURL(outputPath, IntPtr.Zero, attributes, out _writer));

            var keyMajor = MfInterop.MF_MT_MAJOR_TYPE;
            var keySubtype = MfInterop.MF_MT_SUBTYPE;
            var keyBitrate = MfInterop.MF_MT_AVG_BITRATE;
            var keyInterlace = MfInterop.MF_MT_INTERLACE_MODE;
            var keyFrameSize = MfInterop.MF_MT_FRAME_SIZE;
            var keyFrameRate = MfInterop.MF_MT_FRAME_RATE;
            var keyPar = MfInterop.MF_MT_PIXEL_ASPECT_RATIO;

            var majorVideo = MfInterop.MFMediaType_Video;
            var h264 = MfInterop.MFVideoFormat_H264;
            var argb32 = MfInterop.MFVideoFormat_ARGB32;

            Marshal.ThrowExceptionForHR(MfInterop.MFCreateMediaType(out videoOut));
            Marshal.ThrowExceptionForHR(videoOut.SetGUID(ref keyMajor, ref majorVideo));
            Marshal.ThrowExceptionForHR(videoOut.SetGUID(ref keySubtype, ref h264));
            Marshal.ThrowExceptionForHR(videoOut.SetUINT32(ref keyBitrate, 8_000_000));
            Marshal.ThrowExceptionForHR(videoOut.SetUINT32(ref keyInterlace, MfInterop.MFVideoInterlace_Progressive));
            Marshal.ThrowExceptionForHR(videoOut.SetUINT64(ref keyFrameSize, MfInterop.Pack(width, height)));
            Marshal.ThrowExceptionForHR(videoOut.SetUINT64(ref keyFrameRate, MfInterop.Pack(fps, 1)));
            Marshal.ThrowExceptionForHR(videoOut.SetUINT64(ref keyPar, MfInterop.Pack(1, 1)));
            Marshal.ThrowExceptionForHR(_writer.AddStream(videoOut, out _videoStreamIndex));

            Marshal.ThrowExceptionForHR(MfInterop.MFCreateMediaType(out videoIn));
            Marshal.ThrowExceptionForHR(videoIn.SetGUID(ref keyMajor, ref majorVideo));
            Marshal.ThrowExceptionForHR(videoIn.SetGUID(ref keySubtype, ref argb32));
            Marshal.ThrowExceptionForHR(videoIn.SetUINT32(ref keyInterlace, MfInterop.MFVideoInterlace_Progressive));
            Marshal.ThrowExceptionForHR(videoIn.SetUINT64(ref keyFrameSize, MfInterop.Pack(width, height)));
            Marshal.ThrowExceptionForHR(videoIn.SetUINT64(ref keyFrameRate, MfInterop.Pack(fps, 1)));
            Marshal.ThrowExceptionForHR(videoIn.SetUINT64(ref keyPar, MfInterop.Pack(1, 1)));
            Marshal.ThrowExceptionForHR(_writer.SetInputMediaType(_videoStreamIndex, videoIn, null));

            if (hasAudio)
            {
                var majorAudio = MfInterop.MFMediaType_Audio;
                var aac = MfInterop.MFAudioFormat_AAC;
                var pcm = MfInterop.MFAudioFormat_PCM;

                var keyBits = MfInterop.MF_MT_AUDIO_BITS_PER_SAMPLE;
                var keySampleRate = MfInterop.MF_MT_AUDIO_SAMPLES_PER_SECOND;
                var keyChannels = MfInterop.MF_MT_AUDIO_NUM_CHANNELS;
                var keyBlockAlign = MfInterop.MF_MT_AUDIO_BLOCK_ALIGNMENT;
                var keyAvgBytes = MfInterop.MF_MT_AUDIO_AVG_BYTES_PER_SECOND;

                Marshal.ThrowExceptionForHR(MfInterop.MFCreateMediaType(out audioOut));
                Marshal.ThrowExceptionForHR(audioOut.SetGUID(ref keyMajor, ref majorAudio));
                Marshal.ThrowExceptionForHR(audioOut.SetGUID(ref keySubtype, ref aac));
                Marshal.ThrowExceptionForHR(audioOut.SetUINT32(ref keyBits, 16));
                Marshal.ThrowExceptionForHR(audioOut.SetUINT32(ref keySampleRate, (uint)audioSampleRate));
                Marshal.ThrowExceptionForHR(audioOut.SetUINT32(ref keyChannels, (uint)audioChannels));
                // MF AAC encoder expects bytes/sec: 24000 bytes/sec = 192 kbps.
                Marshal.ThrowExceptionForHR(audioOut.SetUINT32(ref keyAvgBytes, 24_000));
                Marshal.ThrowExceptionForHR(_writer.AddStream(audioOut, out _audioStreamIndex));

                uint blockAlign = (uint)(audioChannels * 2);
                uint pcmBytesPerSec = (uint)(audioSampleRate * blockAlign);

                Marshal.ThrowExceptionForHR(MfInterop.MFCreateMediaType(out audioIn));
                Marshal.ThrowExceptionForHR(audioIn.SetGUID(ref keyMajor, ref majorAudio));
                Marshal.ThrowExceptionForHR(audioIn.SetGUID(ref keySubtype, ref pcm));
                Marshal.ThrowExceptionForHR(audioIn.SetUINT32(ref keyBits, 16));
                Marshal.ThrowExceptionForHR(audioIn.SetUINT32(ref keySampleRate, (uint)audioSampleRate));
                Marshal.ThrowExceptionForHR(audioIn.SetUINT32(ref keyChannels, (uint)audioChannels));
                Marshal.ThrowExceptionForHR(audioIn.SetUINT32(ref keyBlockAlign, blockAlign));
                Marshal.ThrowExceptionForHR(audioIn.SetUINT32(ref keyAvgBytes, pcmBytesPerSec));
                Marshal.ThrowExceptionForHR(_writer.SetInputMediaType(_audioStreamIndex, audioIn, null));

                _hasAudio = true;
            }

            Marshal.ThrowExceptionForHR(_writer.BeginWriting());
        }
        finally
        {
            MfInterop.SafeRelease(audioIn);
            MfInterop.SafeRelease(audioOut);
            MfInterop.SafeRelease(videoIn);
            MfInterop.SafeRelease(videoOut);
            MfInterop.SafeRelease(attributes);
        }
    }

    public void WriteVideoFrame(ID3D11Texture2D frameTexture, long timestamp100ns, long duration100ns)
    {
        if (_disposed || _workQueue.IsAddingCompleted)
        {
            frameTexture.Dispose();
            return;
        }

        // Prevent unbounded GPU texture accumulation if the encoder is momentarily busy.
        if (Interlocked.Increment(ref _pendingVideoFrames) > 8)
        {
            Interlocked.Decrement(ref _pendingVideoFrames);
            frameTexture.Dispose();
            return;
        }

        try
        {
            _workQueue.Add(() =>
            {
                try
                {
                    WriteVideoFrameOnWorker(frameTexture, timestamp100ns, duration100ns);
                }
                finally
                {
                    Interlocked.Decrement(ref _pendingVideoFrames);
                    frameTexture.Dispose();
                }
            });
        }
        catch
        {
            Interlocked.Decrement(ref _pendingVideoFrames);
            frameTexture.Dispose();
        }
    }

    private static readonly Guid IidID3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    private void WriteVideoFrameOnWorker(ID3D11Texture2D frameTexture, long timestamp100ns, long duration100ns)
    {
        if (_writer == null || _finalized) return;

        IMFMediaBuffer? buffer = null;
        IMFSample? sample = null;
        try
        {
            Guid iid = IidID3D11Texture2D;
            Marshal.ThrowExceptionForHR(
                MfInterop.MFCreateDXGISurfaceBuffer(ref iid, frameTexture.NativePointer, 0, false, out buffer));

            if (buffer is IMF2DBuffer buffer2d)
            {
                Marshal.ThrowExceptionForHR(buffer2d.GetContiguousLength(out uint length));
                Marshal.ThrowExceptionForHR(buffer.SetCurrentLength(length));
            }

            Marshal.ThrowExceptionForHR(MfInterop.MFCreateSample(out sample));
            Marshal.ThrowExceptionForHR(sample.AddBuffer(buffer));
            Marshal.ThrowExceptionForHR(sample.SetSampleTime(timestamp100ns));
            Marshal.ThrowExceptionForHR(sample.SetSampleDuration(duration100ns));
            Marshal.ThrowExceptionForHR(_writer.WriteSample(_videoStreamIndex, sample));
        }
        catch (Exception ex)
        {
            EncodingError?.Invoke($"Video encoding error: {ex.Message}");
        }
        finally
        {
            MfInterop.SafeRelease(sample);
            MfInterop.SafeRelease(buffer);
        }
    }

    public void WriteAudioSamples(byte[] pcm16, int byteCount, long timestamp100ns)
    {
        if (!_hasAudio || _disposed || _workQueue.IsAddingCompleted) return;

        var copy = new byte[byteCount];
        Buffer.BlockCopy(pcm16, 0, copy, 0, byteCount);

        try
        {
            _workQueue.Add(() => WriteAudioSamplesOnWorker(copy, byteCount, timestamp100ns));
        }
        catch
        {
            // Ignore when shutting down.
        }
    }

    private void WriteAudioSamplesOnWorker(byte[] pcm16, int byteCount, long timestamp100ns)
    {
        if (!_hasAudio || _writer == null || _finalized) return;

        IMFMediaBuffer? buffer = null;
        IMFSample? sample = null;
        try
        {
            Marshal.ThrowExceptionForHR(MfInterop.MFCreateMemoryBuffer((uint)byteCount, out buffer));
            Marshal.ThrowExceptionForHR(buffer.Lock(out IntPtr ptr, out _, out _));
            try
            {
                Marshal.Copy(pcm16, 0, ptr, byteCount);
            }
            finally
            {
                Marshal.ThrowExceptionForHR(buffer.Unlock());
            }

            Marshal.ThrowExceptionForHR(buffer.SetCurrentLength((uint)byteCount));
            Marshal.ThrowExceptionForHR(MfInterop.MFCreateSample(out sample));
            Marshal.ThrowExceptionForHR(sample.AddBuffer(buffer));
            Marshal.ThrowExceptionForHR(sample.SetSampleTime(timestamp100ns));

            long duration = (long)byteCount * 10_000_000L / (_audioSampleRate * _audioChannels * 2L);
            Marshal.ThrowExceptionForHR(sample.SetSampleDuration(duration));

            Marshal.ThrowExceptionForHR(_writer.WriteSample(_audioStreamIndex, sample));
        }
        catch (Exception ex)
        {
            EncodingError?.Invoke($"Audio encoding error: {ex.Message}");
        }
        finally
        {
            MfInterop.SafeRelease(sample);
            MfInterop.SafeRelease(buffer);
        }
    }

    public void Complete()
    {
        RunSync(() =>
        {
            if (_writer == null || _finalized) return;
            _finalized = true;
            Marshal.ThrowExceptionForHR(_writer.Finalize());
        });
    }

    private void CleanupNative()
    {
        MfInterop.SafeRelease(_writer);
        _writer = null;
        MfInterop.SafeRelease(_dxgiManager);
        _dxgiManager = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _workQueue.CompleteAdding();
        _workerFinished.Wait(5000);
        _workQueue.Dispose();
        _workerFinished.Dispose();
    }
}
