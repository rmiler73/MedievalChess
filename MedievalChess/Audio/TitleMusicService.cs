using System.Diagnostics;
using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using MedievalChess.Core.Models;

namespace MedievalChess.Audio;

public interface ITitleMusicService : IDisposable
{
    void Configure(GameSettings settings);
    void SetMenuActive(bool isActive);
    void SetDucked(bool ducked);
    void StopImmediate();
}

public sealed class TitleMusicService : ITitleMusicService
{
    public const string SourceAncientFm = "AncientFM";
    public const string SourceRadioRivendell = "RadioRivendell";
    public const string SourceLocalFile = "LocalFile";
    public const string SourceCustomUrl = "CustomUrl";

    // Muzyka w tle gra łagodniej niż efekty i głos lektora
    private const float BackgroundGainScale = 0.45f;
    private const float DuckedGainScale = 0.14f;

    private readonly object _stateLock = new();
    private readonly object _playbackLock = new();

    private CancellationTokenSource? _sessionCts;
    private WaveOut? _outputDevice;
    private MediaFoundationReader? _reader;
    private VolumeSampleProvider? _volumeProvider;

    private int _sessionGeneration;
    private bool _disposed;
    private bool _enabled = true;
    private bool _isMenuActive;
    private bool _isDucked;
    private float _masterVolume = 0.85f;
    private string _sourceId = SourceAncientFm;
    private string _customUrl = string.Empty;

    private float TargetVolume
    {
        get
        {
            float scale = _isDucked ? DuckedGainScale : BackgroundGainScale;
            return Math.Clamp(_masterVolume * scale, 0.0f, 1.0f);
        }
    }

    public void Configure(GameSettings settings)
    {
        bool shouldRestart;
        bool shouldPlay;
        bool shouldStop;

        lock (_stateLock)
        {
            if (_disposed)
                return;

            string newSource = string.IsNullOrWhiteSpace(settings.TitleMusicSource)
                ? SourceAncientFm
                : settings.TitleMusicSource.Trim();
            string newCustomUrl = settings.CustomTitleMusicUrl?.Trim() ?? string.Empty;

            bool sourceChanged = !string.Equals(_sourceId, newSource, StringComparison.OrdinalIgnoreCase)
                || (_sourceId == SourceCustomUrl && !string.Equals(_customUrl, newCustomUrl, StringComparison.OrdinalIgnoreCase));

            bool wasEnabled = _enabled;
            _enabled = settings.TitleMusicEnabled;
            _masterVolume = (float)Math.Clamp(settings.Volume, 0.0, 1.0);
            _sourceId = newSource;
            _customUrl = newCustomUrl;

            UpdateActiveVolumeUnsafe();

            shouldStop = !_enabled || _masterVolume <= 0.001f;
            shouldRestart = _enabled && _isMenuActive && (sourceChanged || !wasEnabled);
            shouldPlay = _enabled && _isMenuActive && _masterVolume > 0.001f && !IsCurrentlyPlayingUnsafe();
        }

        if (shouldStop)
            _ = FadeOutAndStopAsync();
        else if (shouldRestart || shouldPlay)
            StartNewSession();
    }

    public void SetMenuActive(bool isActive)
    {
        bool shouldStart = false;
        bool shouldStop = false;

        lock (_stateLock)
        {
            if (_disposed || _isMenuActive == isActive)
                return;

            _isMenuActive = isActive;
            if (!isActive)
                _isDucked = false;

            if (isActive && _enabled && _masterVolume > 0.001f)
                shouldStart = true;
            else if (!isActive)
                shouldStop = true;
        }

        if (shouldStart)
            StartNewSession();
        else if (shouldStop)
            _ = FadeOutAndStopAsync();
    }

    public void SetDucked(bool ducked)
    {
        lock (_stateLock)
        {
            if (_disposed || _isDucked == ducked)
                return;

            _isDucked = ducked;
            UpdateActiveVolumeUnsafe();
        }
    }

    public void StopImmediate()
    {
        Interlocked.Increment(ref _sessionGeneration);
        CancelCurrentSessionCts();

        lock (_playbackLock)
            DisposePlaybackUnsafe();
    }

    private void StartNewSession()
    {
        int myGen = Interlocked.Increment(ref _sessionGeneration);
        CancelCurrentSessionCts();

        var cts = new CancellationTokenSource();
        string sourceId;
        string customUrl;

        lock (_stateLock)
        {
            if (_disposed)
            {
                cts.Dispose();
                return;
            }

            _sessionCts = cts;
            sourceId = _sourceId;
            customUrl = _customUrl;
        }

        _ = Task.Run(() => RunPlaybackSessionAsync(myGen, sourceId, customUrl, cts.Token));
    }

    private async Task RunPlaybackSessionAsync(int myGen, string sourceId, string customUrl, CancellationToken ct)
    {
        lock (_playbackLock)
            DisposePlaybackUnsafe();

        IReadOnlyList<(string Target, bool IsLocal)> candidates = ResolveCandidates(sourceId, customUrl);
        if (candidates.Count == 0)
            return;

        foreach (var (target, isLocal) in candidates)
        {
            if (ct.IsCancellationRequested || Volatile.Read(ref _sessionGeneration) != myGen)
                return;

            MediaFoundationReader? reader = null;
            WaveOut? output = null;

            try
            {
                reader = new MediaFoundationReader(target);

                if (ct.IsCancellationRequested || Volatile.Read(ref _sessionGeneration) != myGen)
                {
                    reader.Dispose();
                    return;
                }

                var volumeProvider = new VolumeSampleProvider(reader.ToSampleProvider())
                {
                    Volume = 0.0f
                };

                output = new WaveOut();
                output.Init(volumeProvider);

                output.PlaybackStopped += (_, _) =>
                {
                    if (ct.IsCancellationRequested || Volatile.Read(ref _sessionGeneration) != myGen)
                        return;

                    // Pętla dla lokalnego pliku lub automatyczne wznowienie po zerwaniu strumienia
                    _ = Task.Run(async () =>
                    {
                        if (!isLocal)
                            await Task.Delay(2500, ct).ConfigureAwait(false);

                        if (!ct.IsCancellationRequested && Volatile.Read(ref _sessionGeneration) == myGen)
                            await RunPlaybackSessionAsync(myGen, sourceId, customUrl, ct).ConfigureAwait(false);
                    });
                };

                lock (_playbackLock)
                {
                    if (ct.IsCancellationRequested || Volatile.Read(ref _sessionGeneration) != myGen)
                    {
                        output.Dispose();
                        reader.Dispose();
                        return;
                    }

                    DisposePlaybackUnsafe();
                    _reader = reader;
                    _volumeProvider = volumeProvider;
                    _outputDevice = output;
                    output.Play();
                }

                // Płynne wejście głośności (fade-in ~800 ms)
                await FadeVolumeAsync(volumeProvider, 0.0f, () => TargetVolume, durationMs: 800, myGen, ct);
                return;
            }
            catch (OperationCanceledException)
            {
                output?.Dispose();
                reader?.Dispose();
                return;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Nie udało się uruchomić muzyki tła ({target}): {ex.Message}");
                output?.Dispose();
                reader?.Dispose();
            }
        }
    }

    private async Task FadeOutAndStopAsync()
    {
        int myGen = Interlocked.Increment(ref _sessionGeneration);
        CancelCurrentSessionCts();

        VolumeSampleProvider? provider;
        lock (_playbackLock)
            provider = _volumeProvider;

        if (provider is not null)
        {
            float startVol = provider.Volume;
            const int steps = 12;
            for (int i = 1; i <= steps; i++)
            {
                if (Volatile.Read(ref _sessionGeneration) != myGen)
                    return;

                provider.Volume = startVol * (1.0f - (float)i / steps);
                await Task.Delay(32).ConfigureAwait(false);
            }
        }

        if (Volatile.Read(ref _sessionGeneration) != myGen)
            return;

        lock (_playbackLock)
            DisposePlaybackUnsafe();
    }

    private async Task FadeVolumeAsync(
        VolumeSampleProvider provider,
        float fromVol,
        Func<float> getTargetVol,
        int durationMs,
        int myGen,
        CancellationToken ct)
    {
        const int steps = 16;
        int stepDelay = Math.Max(15, durationMs / steps);

        for (int i = 1; i <= steps; i++)
        {
            if (ct.IsCancellationRequested || Volatile.Read(ref _sessionGeneration) != myGen)
                return;

            float t = (float)i / steps;
            provider.Volume = fromVol + (getTargetVol() - fromVol) * t;
            await Task.Delay(stepDelay, ct).ConfigureAwait(false);
        }
    }

    private static IReadOnlyList<(string Target, bool IsLocal)> ResolveCandidates(string sourceId, string customUrl)
    {
        return sourceId switch
        {
            SourceAncientFm =>
            [
                ("https://mediaserv73.live-streams.nl:18058/stream", false),
                ("http://mediaserv73.live-streams.nl:8058/stream", false)
            ],
            SourceRadioRivendell =>
            [
                ("https://play.radiorivendell.com/radio/8000/radio.mp3", false)
            ],
            SourceLocalFile => ResolveLocalFileCandidates(),
            SourceCustomUrl when !string.IsNullOrWhiteSpace(customUrl) =>
            [
                (customUrl, File.Exists(customUrl))
            ],
            _ => []
        };
    }

    private static IReadOnlyList<(string Target, bool IsLocal)> ResolveLocalFileCandidates()
    {
        string[] dirs =
        [
            Path.Combine(AppContext.BaseDirectory, "Assets", "Audio"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MedievalChess")
        ];

        string[] names = ["title_music.mp3", "title_music.wav", "title_music.m4a"];

        foreach (string dir in dirs)
        {
            foreach (string name in names)
            {
                string full = Path.Combine(dir, name);
                if (File.Exists(full))
                    return [(full, true)];
            }
        }

        return [];
    }

    private void UpdateActiveVolumeUnsafe()
    {
        lock (_playbackLock)
        {
            if (_volumeProvider is not null)
                _volumeProvider.Volume = TargetVolume;
        }
    }

    private bool IsCurrentlyPlayingUnsafe()
    {
        lock (_playbackLock)
            return _outputDevice is not null;
    }

    private void CancelCurrentSessionCts()
    {
        CancellationTokenSource? oldCts;
        lock (_stateLock)
        {
            oldCts = _sessionCts;
            _sessionCts = null;
        }

        if (oldCts is not null)
        {
            try
            {
                oldCts.Cancel();
            }
            catch
            {
                // Ignoruj przy zamykaniu
            }
            oldCts.Dispose();
        }
    }

    private void DisposePlaybackUnsafe()
    {
        try
        {
            _outputDevice?.Stop();
        }
        catch
        {
            // Ignoruj przy zamykaniu
        }

        _outputDevice?.Dispose();
        _outputDevice = null;

        _reader?.Dispose();
        _reader = null;

        _volumeProvider = null;
    }

    public void Dispose()
    {
        lock (_stateLock)
        {
            if (_disposed)
                return;
            _disposed = true;
        }

        StopImmediate();
    }
}