using NAudio.Wave;

namespace Rustychops.Editor;

/// <summary>
/// Lightweight, low-latency Karplus-Strong plucked guitar synthesizer for instant note audition on fret entry.
/// Isolated from AlphaTab's TinySoundFont worker to prevent cross-score channel or concurrency crashes.
/// </summary>
public sealed class NoteAuditionSynth : IDisposable
{
    private readonly object _gate = new();
    private WaveOutEvent? _output;
    private bool _disposed;

    public void PlayMidiNote(int midiNote, bool muted = false)
    {
        if (_disposed || midiNote is < 24 or > 108) return;
        double freq = 440.0 * Math.Pow(2.0, (midiNote - 69) / 12.0);

        Task.Run(() =>
        {
            try
            {
                const int sampleRate = 44100;
                double durationSec = muted ? 0.14 : 0.42;
                int totalSamples = (int)(sampleRate * durationSec);
                int period = Math.Max(2, (int)Math.Round(sampleRate / freq));
                var delay = new float[period];
                var rng = Random.Shared;
                for (int i = 0; i < period; i++) delay[i] = (float)(rng.NextDouble() * 2.0 - 1.0);

                var pcm = new byte[totalSamples * 2];
                float decay = muted ? 0.965f : 0.994f;
                int idx = 0;
                for (int n = 0; n < totalSamples; n++)
                {
                    int next = (idx + 1) % period;
                    float sample = delay[idx];
                    delay[idx] = 0.5f * (sample + delay[next]) * decay;
                    idx = next;

                    // Gentle fade-out envelope at the tail to eliminate clicks
                    float env = n > totalSamples - 1200 ? (totalSamples - n) / 1200f : 1f;
                    short s16 = (short)Math.Clamp(sample * env * 0.28f * short.MaxValue, short.MinValue, short.MaxValue);
                    pcm[n * 2] = (byte)(s16 & 0xFF);
                    pcm[n * 2 + 1] = (byte)((s16 >> 8) & 0xFF);
                }

                lock (_gate)
                {
                    if (_disposed) return;
                    StopInternal();
                    var provider = new RawSourceWaveStream(new System.IO.MemoryStream(pcm), new WaveFormat(sampleRate, 16, 1));
                    var waveOut = new WaveOutEvent { DesiredLatency = 60 };
                    waveOut.Init(provider);
                    waveOut.PlaybackStopped += (_, _) =>
                    {
                        try { provider.Dispose(); } catch { }
                    };
                    _output = waveOut;
                    waveOut.Play();
                }
            }
            catch
            {
                // Best-effort audition only; never fail editing if an audio device is busy/unavailable.
            }
        });
    }

    private void StopInternal()
    {
        if (_output == null) return;
        try { _output.Stop(); _output.Dispose(); } catch { }
        _output = null;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            StopInternal();
        }
    }
}
