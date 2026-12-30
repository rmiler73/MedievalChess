using System.Diagnostics;
using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using MedievalChess.Core.Models;

namespace MedievalChess.Audio;

public interface ISoundEffectService : IDisposable
{
    void Configure(bool enabled, double volume);
    void Play(SoundEffectType effect);
    void PlayForMove(MoveRecord record, GameStatus statusAfter, PieceColor playerColor);
}

public sealed class SoundEffectService : ISoundEffectService
{
    private const int SampleRate = 44100;
    private const int Channels = 2;

    private readonly object _sync = new();
    private readonly string _customSfxRoot;
    private readonly Dictionary<SoundEffectType, float[]> _sampleCache = [];
    private readonly WaveFormat _mixerFormat = WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, Channels);

    private WaveOut? _outputDevice;
    private MixingSampleProvider? _mixer;
    private bool _audioUnavailable;
    private bool _enabled = true;
    private float _volume = 0.85f;

    public SoundEffectService()
    {
        _customSfxRoot = Path.Combine(AppContext.BaseDirectory, "Assets", "Audio", "Sfx");
    }

    public void Configure(bool enabled, double volume)
    {
        lock (_sync)
        {
            _enabled = enabled;
            _volume = (float)Math.Clamp(volume, 0.0, 1.0);
        }
    }

    public void PlayForMove(MoveRecord record, GameStatus statusAfter, PieceColor playerColor)
    {
        SoundEffectType effect = statusAfter switch
        {
            GameStatus.CheckmateWhiteWins => playerColor == PieceColor.White ? SoundEffectType.Victory : SoundEffectType.Defeat,
            GameStatus.CheckmateBlackWins => playerColor == PieceColor.Black ? SoundEffectType.Victory : SoundEffectType.Defeat,
            GameStatus.Stalemate
                or GameStatus.DrawInsufficientMaterial
                or GameStatus.DrawFiftyMoveRule
                or GameStatus.DrawThreefoldRepetition => SoundEffectType.Draw,
            GameStatus.Check => SoundEffectType.Check,
            _ when record.Move.Promotion.HasValue => SoundEffectType.Promotion,
            _ when record.Move.IsCastlingKingside || record.Move.IsCastlingQueenside => SoundEffectType.Castle,
            _ when record.Move.IsCapture => SoundEffectType.Capture,
            _ => SoundEffectType.Move
        };

        Play(effect);
    }

    public void Play(SoundEffectType effect)
    {
        lock (_sync)
        {
            if (!_enabled || _volume <= 0.001f || _audioUnavailable)
                return;

            if (!EnsureMixerReady())
                return;

            if (!_sampleCache.TryGetValue(effect, out float[]? samples))
            {
                samples = TryLoadCustomFile(effect) ?? SynthesizeEffect(effect);
                _sampleCache[effect] = samples;
            }

            if (samples.Length == 0)
                return;

            _mixer!.AddMixerInput(new CachedSampleProvider(samples, _mixerFormat, _volume));
        }
    }

    private bool EnsureMixerReady()
    {
        if (_outputDevice is not null && _mixer is not null)
            return true;

        try
        {
            _mixer = new MixingSampleProvider(_mixerFormat) { ReadFully = true };
            _outputDevice = new WaveOut();
            _outputDevice.Init(_mixer);
            _outputDevice.Play();
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Audio SFX niedostępne: {ex.Message}");
            _audioUnavailable = true;
            return false;
        }
    }

    private float[]? TryLoadCustomFile(SoundEffectType effect)
    {
        string baseName = effect.ToString().ToLowerInvariant();
        string? filePath = new[] { ".wav", ".mp3" }
            .Select(ext => Path.Combine(_customSfxRoot, baseName + ext))
            .FirstOrDefault(File.Exists);

        if (filePath is null)
            return null;

        try
        {
            using var reader = new AudioFileReader(filePath);
            ISampleProvider provider = reader;

            if (provider.WaveFormat.SampleRate != SampleRate)
                provider = new WdlResamplingSampleProvider(provider, SampleRate);

            if (provider.WaveFormat.Channels == 1)
                provider = new MonoToStereoSampleProvider(provider);

            var list = new List<float>(SampleRate);
            float[] buffer = new float[4096];
            int read;
            while ((read = provider.Read(buffer.AsSpan())) > 0)
            {
                for (int i = 0; i < read; i++)
                    list.Add(buffer[i]);
            }

            return list.ToArray();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Błąd ładowania pliku SFX '{filePath}': {ex.Message}");
            return null;
        }
    }

    private static float[] SynthesizeEffect(SoundEffectType effect) => effect switch
    {
        SoundEffectType.Move => CreateWoodMove(0.14),
        SoundEffectType.Capture => CreateCaptureSound(),
        SoundEffectType.Castle => CreateCastleSound(),
        SoundEffectType.Check => CreateCheckHorn(),
        SoundEffectType.Promotion => CreatePromotionFanfare(),
        SoundEffectType.Victory => CreateVictoryFanfare(),
        SoundEffectType.Defeat => CreateDefeatCadence(),
        SoundEffectType.Draw => CreateDrawCadence(),
        SoundEffectType.UiClick => CreateUiClick(),
        _ => CreateWoodMove(0.14)
    };

    private static float[] CreateWoodMove(double durationSec, double pitchScale = 1.0, double gain = 0.72)
    {
        int frames = (int)(SampleRate * durationSec);
        float[] stereo = new float[frames * Channels];
        var rng = new Random(1337);

        for (int i = 0; i < frames; i++)
        {
            double t = (double)i / SampleRate;
            double freq = (185.0 - 95.0 * Math.Min(1.0, t / 0.045)) * pitchScale;
            double body = Math.Sin(2.0 * Math.PI * freq * t) * Math.Exp(-t * 36.0);
            double overtone = Math.Sin(2.0 * Math.PI * (410.0 * pitchScale) * t) * Math.Exp(-t * 78.0) * 0.35;
            double tap = (rng.NextDouble() * 2.0 - 1.0) * Math.Exp(-t * 170.0) * 0.32;
            double attack = Math.Min(1.0, t / 0.0025);

            float sample = (float)Math.Clamp((body + overtone + tap) * attack * gain, -0.95, 0.95);
            stereo[i * 2] = sample;
            stereo[i * 2 + 1] = sample;
        }

        return stereo;
    }

    private static float[] CreateCaptureSound()
    {
        int frames = (int)(SampleRate * 0.28);
        float[] stereo = new float[frames * Channels];
        var rng = new Random(4242);

        float[] knock1 = CreateWoodMove(0.12, pitchScale: 1.15, gain: 0.62);
        float[] knock2 = CreateWoodMove(0.15, pitchScale: 0.85, gain: 0.82);

        MixInto(stereo, knock1, 0);
        MixInto(stereo, knock2, (int)(SampleRate * 0.032));

        // Subtelny, średniowieczny błysk stali przy zbiciu figury
        for (int i = 0; i < frames; i++)
        {
            double t = (double)i / SampleRate;
            double attack = Math.Min(1.0, t / 0.004);
            double env = Math.Exp(-t * 16.0) * attack * 0.14;
            double blade =
                Math.Sin(2.0 * Math.PI * 1920.0 * t) * 0.50 +
                Math.Sin(2.0 * Math.PI * 2740.0 * t) * 0.32 +
                Math.Sin(2.0 * Math.PI * 3610.0 * t) * 0.18 +
                (rng.NextDouble() * 2.0 - 1.0) * Math.Exp(-t * 85.0) * 0.25;

            float val = (float)(blade * env);
            stereo[i * 2] = Math.Clamp(stereo[i * 2] + val * 0.95f, -0.95f, 0.95f);
            stereo[i * 2 + 1] = Math.Clamp(stereo[i * 2 + 1] + val * 1.05f, -0.95f, 0.95f);
        }

        return stereo;
    }

    private static float[] CreateCastleSound()
    {
        int frames = (int)(SampleRate * 0.32);
        float[] stereo = new float[frames * Channels];

        MixInto(stereo, CreateWoodMove(0.14, pitchScale: 0.95, gain: 0.72), 0);
        MixInto(stereo, CreateWoodMove(0.14, pitchScale: 1.08, gain: 0.68), (int)(SampleRate * 0.13));

        return stereo;
    }

    private static float[] CreateCheckHorn()
    {
        int frames = (int)(SampleRate * 0.48);
        float[] stereo = new float[frames * Channels];
        AddHornNote(stereo, 0.0, 0.46, 392.00, 0.28); // G4
        AddHornNote(stereo, 0.03, 0.44, 587.33, 0.26); // D5
        return stereo;
    }

    private static float[] CreatePromotionFanfare()
    {
        int frames = (int)(SampleRate * 0.68);
        float[] stereo = new float[frames * Channels];
        AddHornNote(stereo, 0.00, 0.22, 523.25, 0.24); // C5
        AddHornNote(stereo, 0.10, 0.24, 659.25, 0.25); // E5
        AddHornNote(stereo, 0.20, 0.26, 783.99, 0.27); // G5
        AddHornNote(stereo, 0.30, 0.36, 1046.50, 0.30); // C6
        return stereo;
    }

    private static float[] CreateVictoryFanfare()
    {
        int frames = (int)(SampleRate * 1.25);
        float[] stereo = new float[frames * Channels];
        AddHornNote(stereo, 0.00, 0.20, 523.25, 0.28); // C5
        AddHornNote(stereo, 0.16, 0.20, 659.25, 0.28); // E5
        AddHornNote(stereo, 0.32, 0.22, 783.99, 0.30); // G5
        AddHornNote(stereo, 0.50, 0.72, 1046.50, 0.34); // C6
        AddHornNote(stereo, 0.50, 0.72, 523.25, 0.20); // C5 oktawa w dole
        return stereo;
    }

    private static float[] CreateDefeatCadence()
    {
        int frames = (int)(SampleRate * 1.05);
        float[] stereo = new float[frames * Channels];
        AddHornNote(stereo, 0.00, 0.32, 293.66, 0.28); // D4
        AddHornNote(stereo, 0.28, 0.32, 261.63, 0.27); // C4
        AddHornNote(stereo, 0.56, 0.48, 220.00, 0.30); // A3
        return stereo;
    }

    private static float[] CreateDrawCadence()
    {
        int frames = (int)(SampleRate * 0.72);
        float[] stereo = new float[frames * Channels];
        AddHornNote(stereo, 0.00, 0.34, 587.33, 0.24); // D5
        AddHornNote(stereo, 0.24, 0.46, 440.00, 0.24); // A4
        return stereo;
    }

    private static float[] CreateUiClick()
    {
        return CreateWoodMove(0.05, pitchScale: 1.85, gain: 0.32);
    }

    private static void AddHornNote(float[] target, double startSec, double durationSec, double freq, double amplitude)
    {
        int startFrame = (int)(startSec * SampleRate);
        int lengthFrames = (int)(durationSec * SampleRate);
        int totalFrames = target.Length / Channels;

        for (int i = 0; i < lengthFrames && (startFrame + i) < totalFrames; i++)
        {
            double t = (double)i / SampleRate;
            double attack = Math.Min(1.0, t / 0.022);
            double release = Math.Min(1.0, (durationSec - t) / 0.14);
            double env = attack * Math.Clamp(release, 0.0, 1.0) * Math.Exp(-t * 1.8);

            // Ciepła barwa rogu średniowiecznego (harmoniczne parzyste i nieparzyste)
            double wave =
                Math.Sin(2.0 * Math.PI * freq * t) * 0.62 +
                Math.Sin(2.0 * Math.PI * freq * 2.0 * t) * 0.24 +
                Math.Sin(2.0 * Math.PI * freq * 3.0 * t) * 0.10 +
                Math.Sin(2.0 * Math.PI * freq * 4.0 * t) * 0.04;

            float val = (float)(wave * env * amplitude);
            int idx = (startFrame + i) * Channels;
            target[idx] = Math.Clamp(target[idx] + val, -0.95f, 0.95f);
            target[idx + 1] = Math.Clamp(target[idx + 1] + val, -0.95f, 0.95f);
        }
    }

    private static void MixInto(float[] destination, float[] source, int startFrame)
    {
        int destOffset = startFrame * Channels;
        int len = Math.Min(source.Length, destination.Length - destOffset);
        for (int i = 0; i < len; i++)
            destination[destOffset + i] = Math.Clamp(destination[destOffset + i] + source[i], -0.95f, 0.95f);
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _outputDevice?.Stop();
            _outputDevice?.Dispose();
            _outputDevice = null;
            _mixer = null;
        }
    }

    private sealed class CachedSampleProvider : ISampleProvider
    {
        private readonly float[] _samples;
        private readonly float _volume;
        private int _position;

        public WaveFormat WaveFormat { get; }

        public CachedSampleProvider(float[] samples, WaveFormat waveFormat, float volume)
        {
            _samples = samples;
            WaveFormat = waveFormat;
            _volume = volume;
        }

        public int Read(Span<float> buffer)
        {
            int available = _samples.Length - _position;
            if (available <= 0)
                return 0;

            int toCopy = Math.Min(available, buffer.Length);
            for (int i = 0; i < toCopy; i++)
                buffer[i] = _samples[_position + i] * _volume;

            _position += toCopy;
            return toCopy;
        }

        public int Read(float[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
    }
}