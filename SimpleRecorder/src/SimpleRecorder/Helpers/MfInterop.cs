using Vortice.MediaFoundation;

namespace SimpleRecorder.Helpers;

internal static class MfInterop
{
    private static bool _started;
    private static readonly object Gate = new();

    public static void EnsureMfStarted()
    {
        lock (Gate)
        {
            if (_started) return;
            MediaFactory.MFStartup(true).CheckError();
            _started = true;
        }
    }

    public static void ShutdownMf()
    {
        lock (Gate)
        {
            if (!_started) return;
            MediaFactory.MFShutdown();
            _started = false;
        }
    }

    public static long Pack(int high, int low) => ((long)high << 32) | (uint)low;
}
