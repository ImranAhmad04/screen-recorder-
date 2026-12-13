using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace SimpleRecorder.Services;

public sealed class AudioMixer : ISampleProvider
{
    private readonly List<ISampleProvider> _sources = new();
    private readonly object _lock = new();
    private float[] _scratch = new float[8192];

    public WaveFormat WaveFormat { get; }

    public AudioMixer(WaveFormat format)
    {
        WaveFormat = format;
    }

    public void AddSource(ISampleProvider source)
    {
        ISampleProvider normalized = source;

        if (normalized.WaveFormat.Channels == 1)
        {
            normalized = new MonoToStereoSampleProvider(normalized);
        }
        else if (normalized.WaveFormat.Channels > 2)
        {
            var mux = new MultiplexingSampleProvider([normalized], 2);
            mux.ConnectInputToOutput(0, 0);
            mux.ConnectInputToOutput(1, 1);
            normalized = mux;
        }

        if (normalized.WaveFormat.SampleRate != WaveFormat.SampleRate)
        {
            normalized = new WdlResamplingSampleProvider(normalized, WaveFormat.SampleRate);
        }

        lock (_lock)
        {
            _sources.Add(normalized);
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        Array.Clear(buffer, offset, count);

        lock (_lock)
        {
            if (_sources.Count == 0)
                return count;

            if (_scratch.Length < count)
                _scratch = new float[count];

            int maxRead = 0;
            foreach (var source in _sources)
            {
                int read = source.Read(_scratch, 0, count);
                if (read > maxRead) maxRead = read;

                for (int i = 0; i < read; i++)
                    buffer[offset + i] += _scratch[i];
            }

            for (int i = 0; i < maxRead; i++)
                buffer[offset + i] = Math.Clamp(buffer[offset + i], -1f, 1f);

            return maxRead;
        }
    }
}
