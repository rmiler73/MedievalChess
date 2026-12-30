namespace MedievalChess.Core.Models;

public sealed class GameSettings
{
    public DifficultyLevel Difficulty { get; set; } = DifficultyLevel.Page;
    public InputMode InputMode { get; set; } = InputMode.ScreenBoard;
    public PieceColor PlayerColor { get; set; } = PieceColor.White;

    // Ustawienia oprawy i wsparcia dla najmłodszych
    public string PieceSetName { get; set; } = "Medieval";
    public bool ShowLegalMoves { get; set; } = true;
    public bool ShowThreatenedSquares { get; set; } = true;
    public bool EnableHints { get; set; } = true;
    public bool AllowUndo { get; set; } = true;

    // Audio i lektor średniowieczny
    public bool SoundEffectsEnabled { get; set; } = true;
    public bool VoiceAnnouncerEnabled { get; set; } = true;
    public string TtsProvider { get; set; } = "OfflineFallback";
    public string TtsApiKey { get; set; } = string.Empty;
    public string TtsVoiceId { get; set; } = string.Empty;

    // Kamera (Etap 4)
    public int CameraDeviceIndex { get; set; } = 0;
}