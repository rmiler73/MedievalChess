using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MedievalChess.Audio;
using MedievalChess.Core;
using MedievalChess.Core.Models;
using MedievalChess.Views.Styles;

namespace MedievalChess.ViewModels;

public sealed record TtsProviderOption(string Id, string Label, string VoiceHint)
{
    public override string ToString() => Label;
}

public sealed record MusicSourceOption(string Id, string Label, string Hint)
{
    public override string ToString() => Label;
}

public sealed partial class GameBoardViewModel
{
    public string AppVersionText => $"Wersja {AppVersionProvider.Current}";

    public IReadOnlyList<MusicSourceOption> TitleMusicSources { get; } =
    [
        new(TitleMusicService.SourceAncientFm, "Ancient FM — Średniowiecze i Renesans (Radio)", "Radio internetowe non-profit bez reklam: lutnie, harfy, muzyka dawna."),
        new(TitleMusicService.SourceRadioRivendell, "Radio Rivendell — Fantasy i folk (Radio)", "Instrumentalne utwory średniowieczne, celtyckie i fantasy."),
        new(TitleMusicService.SourceLocalFile, "Plik lokalny (Assets\\Audio\\title_music.mp3)", "Odtwarza w pętli Twój własny plik MP3/WAV bez dostępu do internetu."),
        new(TitleMusicService.SourceCustomUrl, "Własny adres radia (URL)", "Wklej poniżej bezpośredni adres strumienia MP3/AAC.")
    ];

    public IReadOnlyList<TtsProviderOption> TtsProviders { get; } =
    [
        new(VoiceAnnouncerService.ProviderPiper, "Piper AI — Polski męski (Offline + Cache)", "Lokalny głos AI (pl_PL-darkman-medium) bez internetu i bez klucza API."),
        new(VoiceAnnouncerService.ProviderOffline, "Wbudowany głos Windows (Offline)", "Używa zainstalowanego głosu polskiego Windows (bez klucza API)."),
        new(VoiceAnnouncerService.ProviderOpenAi, "OpenAI TTS (Online + Cache)", "Głos np. onyx, ash, fable (puste = onyx)."),
        new(VoiceAnnouncerService.ProviderElevenLabs, "ElevenLabs (Online + Cache)", "Wklej Voice ID z panelu ElevenLabs (puste = domyślny głos)."),
        new(VoiceAnnouncerService.ProviderAzure, "Azure Speech (Online + Cache)", "Np. pl-PL-MarekNeural lub pl-PL-ZofiaNeural (puste = Marek).")
    ];

    [ObservableProperty] private DifficultyProfile _selectedDifficulty;
    [ObservableProperty] private bool _playAsWhite;
    [ObservableProperty] private bool _playAsBlack;

    [ObservableProperty] private bool _showLegalMoves;
    [ObservableProperty] private bool _showThreatenedSquares;
    [ObservableProperty] private bool _enableHints;
    [ObservableProperty] private bool _allowUndo;

    [ObservableProperty] private bool _soundEffectsEnabled;
    [ObservableProperty] private bool _voiceAnnouncerEnabled;
    [ObservableProperty] private bool _titleMusicEnabled;
    [ObservableProperty] private MusicSourceOption _selectedTitleMusicSource;
    [ObservableProperty] private string _customTitleMusicUrl;
    [ObservableProperty] private int _masterVolumePercent;
    [ObservableProperty] private TtsProviderOption _selectedTtsProvider;
    [ObservableProperty] private string _ttsApiKey;
    [ObservableProperty] private string _ttsVoiceId;
    [ObservableProperty] private string _ttsRegion;

    [ObservableProperty] private bool _isOptionsOpen;
    [ObservableProperty] private bool _isExitConfirmOpen;
    [ObservableProperty] private bool _isTestingVoice;
    [ObservableProperty] private string _audioStatusMessage = string.Empty;
    [ObservableProperty] private bool _hasAudioStatusMessage;

    public bool IsCustomMusicUrlSelected => SelectedTitleMusicSource.Id == TitleMusicService.SourceCustomUrl;
    public string TitleMusicHint => SelectedTitleMusicSource.Hint;
    public bool IsOnlineTtsSelected => SelectedTtsProvider.Id is VoiceAnnouncerService.ProviderOpenAi
        or VoiceAnnouncerService.ProviderElevenLabs
        or VoiceAnnouncerService.ProviderAzure;
    public bool IsAzureTtsSelected => SelectedTtsProvider.Id == VoiceAnnouncerService.ProviderAzure;
    public string TtsVoiceHint => SelectedTtsProvider.VoiceHint;
    public string VolumeDisplayText => $"{MasterVolumePercent}%";

    partial void OnSelectedDifficultyChanged(DifficultyProfile value)
    {
        if (value.DefaultHintsEnabled)
        {
            ShowLegalMoves = true;
            EnableHints = true;
        }
        StatusMessage = $"{value.Title}: {value.Subtitle}";
        SaveCurrentSettings();
        RefreshBoardVisuals();
    }

    partial void OnShowLegalMovesChanged(bool value)
    {
        SaveCurrentSettings();
        RefreshBoardVisuals();
    }

    partial void OnShowThreatenedSquaresChanged(bool value)
    {
        SaveCurrentSettings();
        RefreshBoardVisuals();
    }

    partial void OnEnableHintsChanged(bool value) => SaveCurrentSettings();
    partial void OnAllowUndoChanged(bool value) => SaveCurrentSettings();

    partial void OnSoundEffectsEnabledChanged(bool value) { SaveCurrentSettings(); ApplyAudioSettings(); }
    partial void OnVoiceAnnouncerEnabledChanged(bool value) { SaveCurrentSettings(); ApplyAudioSettings(); }
    partial void OnTitleMusicEnabledChanged(bool value) { SaveCurrentSettings(); ApplyAudioSettings(); }
    partial void OnCustomTitleMusicUrlChanged(string value) { SaveCurrentSettings(); ApplyAudioSettings(); }
    partial void OnTtsApiKeyChanged(string value) { SaveCurrentSettings(); ApplyAudioSettings(); }
    partial void OnTtsVoiceIdChanged(string value) { SaveCurrentSettings(); ApplyAudioSettings(); }
    partial void OnTtsRegionChanged(string value) { SaveCurrentSettings(); ApplyAudioSettings(); }

    partial void OnSelectedTitleMusicSourceChanged(MusicSourceOption value)
    {
        OnPropertyChanged(nameof(IsCustomMusicUrlSelected));
        OnPropertyChanged(nameof(TitleMusicHint));
        SaveCurrentSettings();
        ApplyAudioSettings();
    }

    partial void OnMasterVolumePercentChanged(int value)
    {
        OnPropertyChanged(nameof(VolumeDisplayText));
        SaveCurrentSettings();
        ApplyAudioSettings();
    }

    partial void OnSelectedTtsProviderChanged(TtsProviderOption value)
    {
        OnPropertyChanged(nameof(IsOnlineTtsSelected));
        OnPropertyChanged(nameof(IsAzureTtsSelected));
        OnPropertyChanged(nameof(TtsVoiceHint));
        ClearAudioStatus();
        SaveCurrentSettings();
        ApplyAudioSettings();
    }

    partial void OnPlayAsWhiteChanged(bool value)
    {
        if (value && PlayAsBlack) PlayAsBlack = false;
        OnPropertyChanged(nameof(PlayerColor));
        SaveCurrentSettings();
    }

    partial void OnPlayAsBlackChanged(bool value)
    {
        if (value && PlayAsWhite) PlayAsWhite = false;
        OnPropertyChanged(nameof(PlayerColor));
        SaveCurrentSettings();
    }

    [RelayCommand]
    private void OpenOptions()
    {
        _soundEffects.Play(SoundEffectType.UiClick);
        ClearAudioStatus();
        IsExitConfirmOpen = false;
        IsOptionsOpen = true;
    }

    [RelayCommand]
    private void CloseOptions()
    {
        _soundEffects.Play(SoundEffectType.UiClick);
        _voiceAnnouncer.Stop();
        _titleMusic.SetDucked(false);
        IsOptionsOpen = false;
    }

    [RelayCommand]
    private void RequestExit()
    {
        _soundEffects.Play(SoundEffectType.UiClick);
        IsOptionsOpen = false;
        IsExitConfirmOpen = true;
    }

    [RelayCommand]
    private void CancelExit()
    {
        _soundEffects.Play(SoundEffectType.UiClick);
        IsExitConfirmOpen = false;
    }

    [RelayCommand]
    private async Task TestVoiceAsync()
    {
        if (IsTestingVoice)
            return;

        IsTestingVoice = true;
        _titleMusic.SetDucked(true);
        SetAudioStatus("Przygotowuję próbkę głosu...");

        try
        {
            SaveCurrentSettings();
            ApplyAudioSettings();
            _soundEffects.Play(SoundEffectType.UiClick);

            var result = await _voiceAnnouncer.TestVoiceAsync(MedievalPhraseBuilder.BuildTestPhrase());
            SetAudioStatus(result.Message);
            _ = RestoreMusicVolumeAfterDelayAsync(4200);
        }
        finally
        {
            IsTestingVoice = false;
        }
    }

    private async Task RestoreMusicVolumeAfterDelayAsync(int delayMs)
    {
        await Task.Delay(delayMs);
        if (!IsTestingVoice)
            _titleMusic.SetDucked(false);
    }

    [RelayCommand]
    private void ClearVoiceCache()
    {
        int removed = _voiceAnnouncer.ClearCache();
        SetAudioStatus(removed > 0
            ? $"Usunięto {removed} zapisanych plików głosowych z bufora."
            : "Bufor głosowy jest już pusty.");
    }

    private void SetPlayerColor(bool asWhite)
    {
        _playAsWhite = asWhite;
        _playAsBlack = !asWhite;
        OnPropertyChanged(nameof(PlayAsWhite));
        OnPropertyChanged(nameof(PlayAsBlack));
        OnPropertyChanged(nameof(PlayerColor));
        SaveCurrentSettings();
    }

    private void ApplyAudioSettings()
    {
        double vol = Math.Clamp(MasterVolumePercent / 100.0, 0.0, 1.0);
        _soundEffects.Configure(SoundEffectsEnabled, vol);

        _settings.SoundEffectsEnabled = SoundEffectsEnabled;
        _settings.VoiceAnnouncerEnabled = VoiceAnnouncerEnabled;
        _settings.TitleMusicEnabled = TitleMusicEnabled;
        _settings.TitleMusicSource = SelectedTitleMusicSource.Id;
        _settings.CustomTitleMusicUrl = CustomTitleMusicUrl;
        _settings.Volume = vol;
        _settings.TtsProvider = SelectedTtsProvider.Id;
        _settings.TtsApiKey = TtsApiKey;
        _settings.TtsVoiceId = TtsVoiceId;
        _settings.TtsRegion = TtsRegion;

        _voiceAnnouncer.Configure(_settings);
        _titleMusic.Configure(_settings);
    }

    private void SaveCurrentSettings()
    {
        _settings.Difficulty = SelectedDifficulty.Level;
        _settings.PlayerColor = PlayerColor;
        _settings.PieceSetName = PieceSetProvider.MedievalSetName;
        _settings.ShowLegalMoves = ShowLegalMoves;
        _settings.ShowThreatenedSquares = ShowThreatenedSquares;
        _settings.EnableHints = EnableHints;
        _settings.AllowUndo = AllowUndo;
        _settings.SoundEffectsEnabled = SoundEffectsEnabled;
        _settings.VoiceAnnouncerEnabled = VoiceAnnouncerEnabled;
        _settings.TitleMusicEnabled = TitleMusicEnabled;
        _settings.TitleMusicSource = SelectedTitleMusicSource.Id;
        _settings.CustomTitleMusicUrl = CustomTitleMusicUrl;
        _settings.Volume = Math.Clamp(MasterVolumePercent / 100.0, 0.0, 1.0);
        _settings.TtsProvider = SelectedTtsProvider.Id;
        _settings.TtsApiKey = TtsApiKey;
        _settings.TtsVoiceId = TtsVoiceId;
        _settings.TtsRegion = TtsRegion;
        _settingsService.Save(_settings);
    }

    private void SetAudioStatus(string message)
    {
        AudioStatusMessage = message;
        HasAudioStatusMessage = !string.IsNullOrWhiteSpace(message);
    }

    private void ClearAudioStatus()
    {
        AudioStatusMessage = string.Empty;
        HasAudioStatusMessage = false;
    }
}