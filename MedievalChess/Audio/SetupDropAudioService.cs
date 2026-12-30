using System.Diagnostics;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using MedievalChess.Core.Models;

namespace MedievalChess.Audio;

public sealed class SetupDropAudioService : IDisposable
{
    private const int SampleRate = 44100;
    private const int VariantsPerPiece = 4;
    private const float OutputGainScale = 0.62f;
    private const float BounceGainScale = 0.30f;

    private static readonly WaveFormat StereoFormat = WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 2);

    private readonly object _lock = new();
    private readonly Dictionary<PieceType, float[][]> _sampleBank = [];

    private MixingSampleProvider? _mixer;
    private WaveOut? _outputDevice;
    private bool _disposed;

    private readonly record struct WoodDropProfile(
        double BodyFreqHz,
        double BoardFreqHz,
        double ClackFreqHz,
        double DurationMs,
        double BodyDecayMs,
        double BoardDecayMs,
        double WeightScale);

    public void WarmUp()
    {
        lock (_lock)
        {
            if (_disposed)
                return;

            EnsureSampleBankUnsafe();
            EnsureOutputStartedUnsafe();
        }
    }

    public void PlayPieceDrop(PieceType pieceType, float masterVolume, float pan, bool isBounce)
    {
        if (masterVolume <= 0.001f)
            return;

        lock (_lock)
        {
            if (_disposed)
                return;

            EnsureSampleBankUnsafe();
            EnsureOutputStartedUnsafe();

            if (_mixer is null || !_sampleBank.TryGetValue(pieceType, out float[][]? variants) || variants.Length == 0)
                return;

            float[] samples = variants[Random.Shared.Next(variants.Length)];
            float gain = Math.Clamp(masterVolume * OutputGainScale * (isBounce ? BounceGainScale : 1.0f), 0.0f, 1.0f);
            double playbackRate = isBounce ? 1.15 : 1.0;

            _mixer.AddMixerInput(new StereoKnockSampleProvider(samples, gain, pan, playbackRate, StereoFormat));
        }
    }

    public void StopAndRelease()
    {
        lock (_lock)
        {
            ReleaseOutputUnsafe();
        }
    }

    private void EnsureSampleBankUnsafe()
    {
        if (_sampleBank.Count > 0)
            return;

        PieceType[] types =
        [
            PieceType.Pawn,
            PieceType.Knight,
            PieceType.Bishop,
            PieceType.Rook,
            PieceType.Queen,
            PieceType.King
        ];

        foreach (PieceType type in types)
        {
            WoodDropProfile profile = GetProfile(type);
            var variants = new float[VariantsPerPiece][];

            for (int v = 0; v < VariantsPerPiece; v++)
            {
                int seed = ((int)type + 1) * 7919 + v * 104729;
                variants[v] = SynthesizeWoodDrop(profile, seed);
            }

            _sampleBank[type] = variants;
        }
    }

    private void EnsureOutputStartedUnsafe()
    {
        if (_outputDevice is not null && _mixer is not null)
            return;

        try
        {
            var mixer = new MixingSampleProvider(StereoFormat)
            {
                ReadFully = true
            };

            var output = new WaveOut
            {
                NumberOfBuffers = 2
            };

            output.Init(new SampleToWaveProvider16(new SoftLimitSampleProvider(mixer)));
            output.Play();

            _mixer = mixer;
            _outputDevice = output;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Nie udało się uruchomić audio rozstawiania bierek: {ex.Message}");
            ReleaseOutputUnsafe();
        }
    }

    private void ReleaseOutputUnsafe()
    {
        try
        {
            _outputDevice?.Stop();
        }
        catch
        {
            // Ignoruj przy zamykaniu lub odłączeniu urządzenia audio
        }

        try
        {
            _outputDevice?.Dispose();
        }
        catch
        {
            // Ignoruj przy zamykaniu
        }

        _outputDevice = null;
        _mixer = null;
    }

    private static WoodDropProfile GetProfile(PieceType type) => type switch
    {
        PieceType.Pawn => new WoodDropProfile(880.0, 290.0, 2350.0, 85.0, 15.0, 22.0, 0.78),
        PieceType.Bishop => new WoodDropProfile(690.0, 245.0, 2050.0, 100.0, 19.0, 26.0, 0.90),
        PieceType.Knight => new WoodDropProfile(640.0, 230.0, 1950.0, 105.0, 20.0, 28.0, 0.94),
        PieceType.Rook => new WoodDropProfile(570.0, 205.0, 1780.0, 115.0, 22.0, 32.0, 1.04),
        PieceType.Queen => new WoodDropProfile(495.0, 180.0, 1620.0, 125.0, 25.0, 36.0, 1.12),
        PieceType.King => new WoodDropProfile(445.0, 165.0, 1520.0, 135.0, 28.0, 40.0, 1.18),
        _ => new WoodDropProfile(720.0, 250.0, 2050.0, 95.0, 18.0, 25.0, 0.88)
    };

    private static float[] SynthesizeWoodDrop(WoodDropProfile p, int seed)
    {
        int sampleCount = (int)Math.Ceiling(SampleRate * (p.DurationMs / 1000.0));
        float[] buffer = new float[sampleCount];
        var rng = new Random(seed);

        double bodyFreq = p.BodyFreqHz * (1.0 + (rng.NextDouble() * 2.0 - 1.0) * 0.045);
        double boardFreq = p.BoardFreqHz * (1.0 + (rng.NextDouble() * 2.0 - 1.0) * 0.035);
        double clackFreq = p.ClackFreqHz * (1.0 + (rng.NextDouble() * 2.0 - 1.0) * 0.06);

        double bodyDecaySec = p.BodyDecayMs / 1000.0;
        double boardDecaySec = p.BoardDecayMs / 1000.0;
        double fadeOutStartSec = Math.Max(0.0, (p.DurationMs - 8.0) / 1000.0);

        double lpNoise = 0.0;
        double prevLpNoise = 0.0;
        double peak = 0.0;

        for (int i = 0; i < sampleCount; i++)
        {
            double t = (double)i / SampleRate;
            double attack = Math.Min(1.0, t / 0.0007);

            // Rezonans drewnianego blatu szachownicy + korpusu figury (stosunek 2.18 daje barwę drewna)
            double boardThump = Math.Sin(2.0 * Math.PI * boardFreq * t) * Math.Exp(-t / boardDecaySec) * 0.48;
            double woodBody = (Math.Sin(2.0 * Math.PI * bodyFreq * t)
                               + 0.34 * Math.Sin(2.0 * Math.PI * bodyFreq * 2.18 * t))
                              * Math.Exp(-t / bodyDecaySec) * 0.56;

            // Krótkie, lakierowane stuknięcie na powierzchni
            double varnishClack = Math.Sin(2.0 * Math.PI * clackFreq * t) * Math.Exp(-t / 0.0065) * 0.36;

            // Bardzo krótki impuls szumu uderzenia (filtrowany jednobiegunowo)
            double rawNoise = rng.NextDouble() * 2.0 - 1.0;
            lpNoise += 0.38 * (rawNoise - lpNoise);
            double transientNoise = lpNoise - prevLpNoise;
            prevLpNoise = lpNoise;
            double impactBurst = (lpNoise * 0.55 + transientNoise * 0.90) * Math.Exp(-t / 0.0028) * 0.72;

            double fadeOut = t > fadeOutStartSec
                ? Math.Clamp(1.0 - (t - fadeOutStartSec) / 0.008, 0.0, 1.0)
                : 1.0;

            double sample = (boardThump + woodBody + varnishClack + impactBurst) * attack * fadeOut;
            buffer[i] = (float)sample;

            double abs = Math.Abs(sample);
            if (abs > peak)
                peak = abs;
        }

        if (peak > 1e-5)
        {
            double targetPeak = 0.88 * Math.Clamp(p.WeightScale / 1.18, 0.62, 1.0);
            float norm = (float)(targetPeak / peak);
            for (int i = 0; i < sampleCount; i++)
                buffer[i] *= norm;
        }

        return buffer;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
                return;

            _disposed = true;
            ReleaseOutputUnsafe();
        }
    }

    private sealed class StereoKnockSampleProvider : ISampleProvider
    {
        private readonly float[] _samples;
        private readonly float _leftGain;
        private readonly float _rightGain;
        private readonly double _playbackRate;
        private double _position;

        public WaveFormat WaveFormat { get; }

        public StereoKnockSampleProvider(
            float[] samples,
            float gain,
            float pan,
            double playbackRate,
            WaveFormat waveFormat)
        {
            _samples = samples;
            _playbackRate = playbackRate;
            WaveFormat = waveFormat;

            double clampedPan = Math.Clamp(pan, -1.0f, 1.0f);
            double angle = (clampedPan + 1.0) * (Math.PI * 0.25);
            _leftGain = (float)(gain * Math.Cos(angle));
            _rightGain = (float)(gain * Math.Sin(angle));
        }

        public int Read(Span<float> buffer)
        {
            int framesRequested = buffer.Length / 2;
            int framesWritten = 0;
            int maxIndex = _samples.Length - 1;

            while (framesWritten < framesRequested)
            {
                int idx = (int)_position;
                if (idx > maxIndex)
                    break;

                float sample;
                if (idx < maxIndex)
                {
                    double frac = _position - idx;
                    sample = (float)(_samples[idx] + (_samples[idx + 1] - _samples[idx]) * frac);
                }
                else
                {
                    sample = _samples[idx];
                }

                buffer[framesWritten * 2] = sample * _leftGain;
                buffer[framesWritten * 2 + 1] = sample * _rightGain;

                _position += _playbackRate;
                framesWritten++;
            }

            return framesWritten * 2;
        }

        public int Read(float[] buffer, int offset, int count)
            => Read(buffer.AsSpan(offset, count));
    }

    private sealed class SoftLimitSampleProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;

        public WaveFormat WaveFormat => _source.WaveFormat;

        public SoftLimitSampleProvider(ISampleProvider source)
        {
            _source = source;
        }

        public int Read(Span<float> buffer)
        {
            int read = _source.Read(buffer);
            for (int i = 0; i < read; i++)
                buffer[i] = MathF.Tanh(buffer[i]);

            return read;
        }

        public int Read(float[] buffer, int offset, int count)
            => Read(buffer.AsSpan(offset, count));
    }
}