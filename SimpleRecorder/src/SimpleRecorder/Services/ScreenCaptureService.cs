using System.Diagnostics;
using System.Runtime.InteropServices;
using SimpleRecorder.Helpers;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace SimpleRecorder.Services;

public sealed class ScreenCaptureService : IDisposable
{
    private static readonly Guid IidGraphicsCaptureItem = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");

    private readonly ID3D11Device _d3dDevice;
    private readonly ID3D11DeviceContext _d3dContext;
    private readonly IDirect3DDevice _winrtDevice;
    private readonly Func<long> _getActiveMfTime100ns;

    private GraphicsCaptureItem? _item;
    private Direct3D11CaptureFramePool? _framePool;
    private GraphicsCaptureSession? _session;
    private ID3D11Texture2D? _copyTexture;

    private long _lastFrameTicks;
    private volatile bool _isPaused;
    private volatile bool _running;

    public ID3D11Device D3DDevice => _d3dDevice;
    public int Width { get; private set; }
    public int Height { get; private set; }

    public event Action<IMFSample>? FrameReady;
    public event Action<string>? ErrorOccurred;

    public ScreenCaptureService(Func<long> getActiveMfTime100ns)
    {
        _getActiveMfTime100ns = getActiveMfTime100ns;
        _d3dDevice = D3D11Interop.CreateD3D11Device();
        _d3dContext = _d3dDevice.ImmediateContext;
        _winrtDevice = D3D11Interop.ToWinRTDevice(_d3dDevice);
    }

    public void InitializePrimaryDisplay()
    {
        if (!GraphicsCaptureSession.IsSupported())
            throw new NotSupportedException(
                "Windows Graphics Capture is not supported on this Windows 10 version or display configuration.");

        _item = CreatePrimaryMonitorItem();
        _item.Closed += OnCaptureItemClosed;

        // H.264 requires even frame dimensions.
        Width = Math.Max(2, _item.Size.Width & ~1);
        Height = Math.Max(2, _item.Size.Height & ~1);

        var desc = new Texture2DDescription
        {
            Width = (uint)Width,
            Height = (uint)Height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource,
            CPUAccessFlags = CpuAccessFlags.None,
            MiscFlags = ResourceOptionFlags.None
        };

        _copyTexture = _d3dDevice.CreateTexture2D(desc);
    }

    public void Start()
    {
        if (_item == null || _copyTexture == null)
            InitializePrimaryDisplay();

        _framePool = Direct3D11CaptureFramePool.CreateFreeThreaded(
            _winrtDevice,
            DirectXPixelFormat.B8G8R8A8UIntNormalized,
            2,
            _item!.Size);

        _session = _framePool.CreateCaptureSession(_item);

        // IsCursorCaptureEnabled requires Windows 10 2004 (19041); skip gracefully on 1903/1909.
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            try
            {
                _session.IsCursorCaptureEnabled = true;
            }
            catch
            {
                // Ignore if cursor capture toggle is unavailable.
            }
        }

        _framePool.FrameArrived += OnFrameArrived;
        _lastFrameTicks = 0;
        _isPaused = false;
        _running = true;

        _session.StartCapture();
    }

    public void Pause() => _isPaused = true;

    public void Resume()
    {
        _lastFrameTicks = 0;
        _isPaused = false;
    }

    public void Stop()
    {
        _running = false;
        if (_framePool != null)
        {
            _framePool.FrameArrived -= OnFrameArrived;
        }
        if (_item != null)
        {
            _item.Closed -= OnCaptureItemClosed;
        }

        _session?.Dispose();
        _framePool?.Dispose();
        _session = null;
        _framePool = null;
    }

    private void OnCaptureItemClosed(GraphicsCaptureItem sender, object args)
    {
        if (_running)
        {
            _running = false;
            ErrorOccurred?.Invoke("The captured display was disconnected or closed.");
        }
    }

    private void OnFrameArrived(Direct3D11CaptureFramePool sender, object args)
    {
        if (!_running || _isPaused) return;

        IMFSample? sample = null;
        try
        {
            using var frame = sender.TryGetNextFrame();
            if (frame == null || _copyTexture == null) return;

            long now = Stopwatch.GetTimestamp();
            long minInterval = Stopwatch.Frequency / 30;
            if (_lastFrameTicks != 0 && now - _lastFrameTicks < minInterval)
                return;

            _lastFrameTicks = now;
            long mfTime = _getActiveMfTime100ns();

            using var sourceTexture = D3D11Interop.ExtractTexture(frame.Surface);
            var sourceBox = new Box(0, 0, 0, Width, Height, 1);
            _d3dContext.CopySubresourceRegion(_copyTexture, 0, 0, 0, 0, sourceTexture, 0, sourceBox);
            _d3dContext.Flush();

            Marshal.ThrowExceptionForHR(
                MfInterop.MFCreateVideoSampleFromSurface(_copyTexture.NativePointer, out sample));
            Marshal.ThrowExceptionForHR(sample.SetSampleTime(mfTime));
            Marshal.ThrowExceptionForHR(sample.SetSampleDuration(10_000_000L / 30L));

            FrameReady?.Invoke(sample);
        }
        catch (Exception ex)
        {
            if (_running)
            {
                _running = false;
                ErrorOccurred?.Invoke($"Screen capture failed: {ex.Message}");
            }
        }
        finally
        {
            MfInterop.SafeRelease(sample);
        }
    }

    private static GraphicsCaptureItem CreatePrimaryMonitorItem()
    {
        IntPtr hMonitor = MonitorFromPoint(new POINT { X = 0, Y = 0 }, 1);
        if (hMonitor == IntPtr.Zero)
            throw new InvalidOperationException("No primary display monitor was found.");

        var interop = GraphicsCaptureItem.As<IGraphicsCaptureItemInterop>();
        Guid iid = IidGraphicsCaptureItem;
        int hr = interop.CreateForMonitor(hMonitor, ref iid, out IntPtr itemPtr);
        Marshal.ThrowExceptionForHR(hr);

        try
        {
            return MarshalInterface<GraphicsCaptureItem>.FromAbi(itemPtr);
        }
        finally
        {
            Marshal.Release(itemPtr);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [ComImport]
    [Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IGraphicsCaptureItemInterop
    {
        [PreserveSig]
        int CreateForWindow([In] IntPtr window, [In] ref Guid iid, out IntPtr result);

        [PreserveSig]
        int CreateForMonitor([In] IntPtr monitor, [In] ref Guid iid, out IntPtr result);
    }

    public void Dispose()
    {
        Stop();
        _copyTexture?.Dispose();
        _copyTexture = null;
        _winrtDevice.Dispose();
        _d3dContext.Dispose();
        _d3dDevice.Dispose();
    }
}
