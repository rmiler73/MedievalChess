using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NAudio.Wave;
using MedievalChess.Core.Models;

namespace MedievalChess.Audio;

public sealed record VoiceTestResult(bool Success, string Message);

public interface IVoiceAnnouncer : IDisposable
{
    string CacheDirectory { get; }
    string PiperDirectory { get; }

    void Configure(GameSettings settings);
    Task SpeakAsync(string? text, CancellationToken ct = default);
    Task<VoiceTestResult> TestVoiceAsync(string sampleText, CancellationToken ct = default);
    void Stop();
    int ClearCache();
}

public sealed class VoiceAnnouncerService : IVoiceAnnouncer
{
    public const string ProviderPiper = "PiperOffline";
    public const string ProviderOffline = "OfflineFallback";
    public const string ProviderOpenAi = "OpenAI";
    public const string ProviderElevenLabs = "ElevenLabs";
    public const string ProviderAzure = "AzureSpeech";

    private const string DefaultPiperModelFile = "pl_PL-darkman-medium.onnx";
    private const string DefaultOpenAiVoice = "onyx";
    private const string DefaultElevenLabsVoiceId = "pNInz6obpgDQGcFmaJgB";
    private const string DefaultAzureVoice = "pl-PL-MarekNeural";
    private const string DefaultAzureRegion = "westeurope";

    private readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly object _playbackLock = new();
    private readonly object _sapiLock = new();

    private WaveOut? _voiceOutput;
    private AudioFileReader? _voiceReader;
    private object? _sapiVoice;
    private bool _sapiInitFailed;
    private int _speakGeneration;

    private bool _enabled = true;
    private double _volume = 0.85;
    private string _provider = ProviderPiper;
    private string _apiKey = string.Empty;
    private string _voiceId = string.Empty;
    private string _region = DefaultAzureRegion;

    public string CacheDirectory { get; }
    public string PiperDirectory { get; }

    public VoiceAnnouncerService(string? customCacheDirectory = null, string? customPiperDirectory = null)
    {
        string appDataRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MedievalChess");

        CacheDirectory = customCacheDirectory ?? Path.Combine(appDataRoot, "AudioCache");
        PiperDirectory = customPiperDirectory ?? Path.Combine(appDataRoot, "Piper");
    }

    public void Configure(GameSettings settings)
    {
        _enabled = settings.VoiceAnnouncerEnabled;
        _volume = Math.Clamp(settings.Volume, 0.0, 1.0);
        _provider = string.IsNullOrWhiteSpace(settings.TtsProvider) ? ProviderPiper : settings.TtsProvider.Trim();
        _apiKey = settings.TtsApiKey?.Trim() ?? string.Empty;
        _voiceId = settings.TtsVoiceId?.Trim() ?? string.Empty;
        _region = string.IsNullOrWhiteSpace(settings.TtsRegion) ? DefaultAzureRegion : settings.TtsRegion.Trim();

        if (!_enabled)
            Stop();
    }

    public async Task SpeakAsync(string? text, CancellationToken ct = default)
    {
        if (!_enabled || _volume <= 0.001 || string.IsNullOrWhiteSpace(text))
            return;

        int myGen = Interlocked.Increment(ref _speakGeneration);
        string cleanText = text.Trim();

        if (_provider == ProviderPiper)
        {
            try
            {
                string wavFile = await GetOrSynthesizePiperAudioAsync(cleanText, ct);
                if (ct.IsCancellationRequested || Volatile.Read(ref _speakGeneration) != myGen)
                    return;

                PlayAudioFile(wavFile);
                return;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Błąd Piper TTS, używam głosu Windows: {ex.Message}");
            }
        }
        else if (ShouldUseOnlineProvider())
        {
            try
            {
                string cachedFile = await GetOrSynthesizeOnlineAudioAsync(cleanText, ct);
                if (ct.IsCancellationRequested || Volatile.Read(ref _speakGeneration) != myGen)
                    return;

                PlayAudioFile(cachedFile);
                return;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Błąd TTS online ({_provider}), używam głosu Windows: {ex.Message}");
            }
        }

        if (ct.IsCancellationRequested || Volatile.Read(ref _speakGeneration) != myGen)
            return;

        SpeakOfflineWindows(cleanText);
    }

    public async Task<VoiceTestResult> TestVoiceAsync(string sampleText, CancellationToken ct = default)
    {
        int myGen = Interlocked.Increment(ref _speakGeneration);
        string cleanText = sampleText.Trim();

        if (_provider == ProviderPiper)
        {
            try
            {
                string wavFile = await GetOrSynthesizePiperAudioAsync(cleanText, ct);
                if (ct.IsCancellationRequested || Volatile.Read(ref _speakGeneration) != myGen)
                    return new VoiceTestResult(false, "Anulowano test głosu.");

                PlayAudioFile(wavFile);
                var (_, modelPath, _) = ResolvePiperPaths();
                string modelName = modelPath is not null ? Path.GetFileNameWithoutExtension(modelPath) : "Piper";
                return new VoiceTestResult(true, $"Odtworzono głos Piper AI ({modelName}) i zapisano w buforze.");
            }
            catch (Exception ex)
            {
                return new VoiceTestResult(false, $"Piper AI: {ex.Message}");
            }
        }

        if (_provider != ProviderOffline)
        {
            if (string.IsNullOrWhiteSpace(_apiKey))
                return new VoiceTestResult(false, "Wpisz klucz API dla wybranego dostawcy głosu (albo wybierz Piper AI lub głos Windows).");

            try
            {
                string cachedFile = await GetOrSynthesizeOnlineAudioAsync(cleanText, ct);
                if (ct.IsCancellationRequested || Volatile.Read(ref _speakGeneration) != myGen)
                    return new VoiceTestResult(false, "Anulowano test głosu.");

                PlayAudioFile(cachedFile);
                return new VoiceTestResult(true, $"Odtworzono głos ({_provider}) i zapisano w lokalnym buforze.");
            }
            catch (Exception ex)
            {
                SpeakOfflineWindows(cleanText);
                return new VoiceTestResult(false, $"Błąd połączenia ({_provider}): {ex.Message}. Użyto awaryjnego głosu Windows.");
            }
        }

        bool ok = SpeakOfflineWindows(cleanText);
        return ok
            ? new VoiceTestResult(true, "Odtworzono wbudowany głos systemu Windows.")
            : new VoiceTestResult(false, "System Windows nie udostępnił syntezatora mowy SAPI.");
    }

    public void Stop()
    {
        Interlocked.Increment(ref _speakGeneration);

        lock (_playbackLock)
        {
            DisposeCurrentPlaybackUnsafe();
        }

        lock (_sapiLock)
        {
            if (_sapiVoice is not null)
            {
                try
                {
                    // SVSFlagsAsync (1) | SVSFPurgeBeforeSpeak (2) = 3 — natychmiast przerywa bieżącą mowę
                    _sapiVoice.GetType().InvokeMember(
                        "Speak",
                        BindingFlags.InvokeMethod,
                        null,
                        _sapiVoice,
                        [string.Empty, 3]);
                }
                catch
                {
                    // Ignoruj przy zamykaniu
                }
            }
        }
    }

    public int ClearCache()
    {
        Stop();
        if (!Directory.Exists(CacheDirectory))
            return 0;

        int deleted = 0;
        foreach (string pattern in new[] { "*.mp3", "*.wav" })
        {
            foreach (string file in Directory.GetFiles(CacheDirectory, pattern))
            {
                try
                {
                    File.Delete(file);
                    deleted++;
                }
                catch
                {
                    // Pomijamy pliki chwilowo zablokowane
                }
            }
        }
        return deleted;
    }

    private (string? ExePath, string? ModelPath, string? Error) ResolvePiperPaths()
    {
        string[] candidateDirs =
        [
            PiperDirectory,
            Path.Combine(AppContext.BaseDirectory, "Assets", "Piper")
        ];

        string? foundDir = candidateDirs.FirstOrDefault(dir => File.Exists(Path.Combine(dir, "piper.exe")));
        if (foundDir is null)
            return (null, null, $"Nie znaleziono pliku piper.exe w folderze {PiperDirectory}.");

        string exePath = Path.Combine(foundDir, "piper.exe");
        string preferredModel = Path.Combine(foundDir, DefaultPiperModelFile);
        string? modelPath = File.Exists(preferredModel)
            ? preferredModel
            : Directory.GetFiles(foundDir, "*.onnx", SearchOption.AllDirectories).FirstOrDefault();

        if (modelPath is null)
            return (exePath, null, $"Nie znaleziono pliku modelu .onnx w folderze {foundDir}.");

        if (!File.Exists(modelPath + ".json"))
            return (exePath, null, $"Brak pliku konfiguracyjnego {Path.GetFileName(modelPath)}.json obok modelu.");

        return (exePath, modelPath, null);
    }

    private async Task<string> GetOrSynthesizePiperAudioAsync(string text, CancellationToken ct)
    {
        var (exePath, modelPath, error) = ResolvePiperPaths();
        if (error is not null || exePath is null || modelPath is null)
            throw new FileNotFoundException(error ?? "Brak plików silnika Piper.");

        Directory.CreateDirectory(CacheDirectory);

        string cacheKeyInput = $"Piper|{Path.GetFileName(modelPath)}|{text}";
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(cacheKeyInput))).ToLowerInvariant();
        string targetPath = Path.Combine(CacheDirectory, $"{hash}.wav");

        if (File.Exists(targetPath) && new FileInfo(targetPath).Length > 44)
            return targetPath;

        string tempPath = Path.Combine(CacheDirectory, $"{hash}.{Guid.NewGuid():N}.tmp.wav");
        string workingDir = Path.GetDirectoryName(exePath)!;
        string espeakDir = Path.Combine(workingDir, "espeak-ng-data");

        var startInfo = new ProcessStartInfo
        {
            FileName = exePath,
            WorkingDirectory = workingDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
        };

        startInfo.ArgumentList.Add("--model");
        startInfo.ArgumentList.Add(modelPath);
        startInfo.ArgumentList.Add("--output_file");
        startInfo.ArgumentList.Add(tempPath);

        if (Directory.Exists(espeakDir))
        {
            startInfo.ArgumentList.Add("--espeak_data");
            startInfo.ArgumentList.Add(espeakDir);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
                throw new InvalidOperationException("Nie udało się uruchomić procesu piper.exe.");

            Task<string> stderrTask = process.StandardError.ReadToEndAsync(ct);

            await process.StandardInput.WriteLineAsync(text);
            await process.StandardInput.FlushAsync(ct);
            process.StandardInput.Close();

            await process.WaitForExitAsync(ct);
            string stderr = await stderrTask;

            if (process.ExitCode != 0 || !File.Exists(tempPath) || new FileInfo(tempPath).Length <= 44)
            {
                string detail = string.IsNullOrWhiteSpace(stderr)
                    ? $"Kod wyjścia: {process.ExitCode}"
                    : stderr.Trim();
                throw new InvalidOperationException($"Błąd syntezy Piper: {detail}");
            }

            File.Move(tempPath, targetPath, overwrite: true);
            return targetPath;
        }
        catch
        {
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch
            {
                // Ignoruj przy sprzątaniu procesu
            }

            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch
            {
                // Ignoruj przy usuwaniu pliku tymczasowego
            }

            throw;
        }
    }

    private bool ShouldUseOnlineProvider()
    {
        return _provider is ProviderOpenAi or ProviderElevenLabs or ProviderAzure
            && !string.IsNullOrWhiteSpace(_apiKey);
    }

    private async Task<string> GetOrSynthesizeOnlineAudioAsync(string text, CancellationToken ct)
    {
        Directory.CreateDirectory(CacheDirectory);

        string resolvedVoice = ResolveVoiceId();
        string cacheKeyInput = $"{_provider}|{_region}|{resolvedVoice}|{text}";
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(cacheKeyInput))).ToLowerInvariant();
        string targetPath = Path.Combine(CacheDirectory, $"{hash}.mp3");

        if (File.Exists(targetPath) && new FileInfo(targetPath).Length > 0)
            return targetPath;

        byte[] audioBytes = _provider switch
        {
            ProviderOpenAi => await SynthesizeOpenAiAsync(text, resolvedVoice, ct),
            ProviderElevenLabs => await SynthesizeElevenLabsAsync(text, resolvedVoice, ct),
            ProviderAzure => await SynthesizeAzureAsync(text, resolvedVoice, ct),
            _ => throw new InvalidOperationException($"Nieobsługiwany dostawca TTS: {_provider}")
        };

        string tempPath = targetPath + $".{Guid.NewGuid():N}.tmp";
        await File.WriteAllBytesAsync(tempPath, audioBytes, ct);
        File.Move(tempPath, targetPath, overwrite: true);
        return targetPath;
    }

    private string ResolveVoiceId() => _provider switch
    {
        ProviderOpenAi => string.IsNullOrWhiteSpace(_voiceId) ? DefaultOpenAiVoice : _voiceId,
        ProviderElevenLabs => string.IsNullOrWhiteSpace(_voiceId) ? DefaultElevenLabsVoiceId : _voiceId,
        ProviderAzure => string.IsNullOrWhiteSpace(_voiceId) ? DefaultAzureVoice : _voiceId,
        _ => string.Empty
    };

    private async Task<byte[]> SynthesizeOpenAiAsync(string text, string voice, CancellationToken ct)
    {
        var payload = new
        {
            model = "gpt-4o-mini-tts",
            input = text,
            voice,
            instructions = "Mów po polsku głębokim, dostojnym głosem średniowiecznego herolda szachowego. Wyraźnie i naturalnie.",
            response_format = "mp3"
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/audio/speech");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"HTTP {(int)response.StatusCode}");

        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    private async Task<byte[]> SynthesizeElevenLabsAsync(string text, string voiceId, CancellationToken ct)
    {
        var payload = new
        {
            text,
            model_id = "eleven_multilingual_v2",
            voice_settings = new { stability = 0.55, similarity_boost = 0.75 }
        };

        string url = $"https://api.elevenlabs.io/v1/text-to-speech/{Uri.EscapeDataString(voiceId)}";
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("xi-api-key", _apiKey);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("audio/mpeg"));
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"HTTP {(int)response.StatusCode}");

        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    private async Task<byte[]> SynthesizeAzureAsync(string text, string voiceName, CancellationToken ct)
    {
        string escapedText = SecurityElement.Escape(text) ?? text;
        string ssml = $"""
            <speak version='1.0' xml:lang='pl-PL'>
                <voice name='{SecurityElement.Escape(voiceName)}'>{escapedText}</voice>
            </speak>
            """;

        string url = $"https://{_region}.tts.speech.microsoft.com/cognitiveservices/v1";
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("Ocp-Apim-Subscription-Key", _apiKey);
        request.Headers.Add("X-Microsoft-OutputFormat", "audio-24khz-48kbitrate-mono-mp3");
        request.Headers.UserAgent.ParseAdd("MedievalChess/1.0");
        request.Content = new StringContent(ssml, Encoding.UTF8, "application/ssml+xml");

        using var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"HTTP {(int)response.StatusCode}");

        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    private void PlayAudioFile(string filePath)
    {
        lock (_playbackLock)
        {
            DisposeCurrentPlaybackUnsafe();

            var reader = new AudioFileReader(filePath)
            {
                Volume = (float)Math.Clamp(_volume, 0.0, 1.0)
            };
            var output = new WaveOut();

            output.PlaybackStopped += (_, _) =>
            {
                lock (_playbackLock)
                {
                    if (ReferenceEquals(_voiceOutput, output))
                        DisposeCurrentPlaybackUnsafe();
                }
            };

            output.Init(reader);
            _voiceReader = reader;
            _voiceOutput = output;
            output.Play();
        }
    }

    private bool SpeakOfflineWindows(string text)
    {
        lock (_playbackLock)
        {
            DisposeCurrentPlaybackUnsafe();
        }

        lock (_sapiLock)
        {
            if (_sapiInitFailed)
                return false;

            try
            {
                if (_sapiVoice is null)
                {
                    Type? sapiType = Type.GetTypeFromProgID("SAPI.SpVoice");
                    if (sapiType is null)
                    {
                        _sapiInitFailed = true;
                        return false;
                    }

                    _sapiVoice = Activator.CreateInstance(sapiType);
                    if (_sapiVoice is null)
                    {
                        _sapiInitFailed = true;
                        return false;
                    }

                    TrySelectPolishSapiVoice(_sapiVoice);
                }

                Type voiceType = _sapiVoice.GetType();
                voiceType.InvokeMember("Volume", BindingFlags.SetProperty, null, _sapiVoice, [(int)Math.Round(_volume * 100.0)]);
                voiceType.InvokeMember("Rate", BindingFlags.SetProperty, null, _sapiVoice, [-1]);
                voiceType.InvokeMember("Speak", BindingFlags.InvokeMethod, null, _sapiVoice, [text, 3]);
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Błąd Windows SAPI: {ex.Message}");
                _sapiInitFailed = true;
                return false;
            }
        }
    }

    private static void TrySelectPolishSapiVoice(object sapiVoice)
    {
        try
        {
            // Language=415 oznacza język polski (LCID 0x0415 = 1045)
            object? voices = sapiVoice.GetType().InvokeMember(
                "GetVoices",
                BindingFlags.InvokeMethod,
                null,
                sapiVoice,
                ["Language=415", string.Empty]);

            if (voices is null)
                return;

            int count = Convert.ToInt32(voices.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, voices, null));
            if (count > 0)
            {
                object? polishVoice = voices.GetType().InvokeMember("Item", BindingFlags.InvokeMethod, null, voices, [0]);
                if (polishVoice is not null)
                    sapiVoice.GetType().InvokeMember("Voice", BindingFlags.SetProperty, null, sapiVoice, [polishVoice]);
            }
        }
        catch
        {
            // Zostawiamy domyślny głos systemowy
        }
    }

    private void DisposeCurrentPlaybackUnsafe()
    {
        try
        {
            _voiceOutput?.Stop();
        }
        catch
        {
            // Ignoruj przy zamykaniu
        }

        _voiceOutput?.Dispose();
        _voiceOutput = null;

        _voiceReader?.Dispose();
        _voiceReader = null;
    }

    public void Dispose()
    {
        Stop();
        _httpClient.Dispose();
    }
}