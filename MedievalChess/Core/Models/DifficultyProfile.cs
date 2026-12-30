namespace MedievalChess.Core.Models;

public sealed record DifficultyProfile(
    DifficultyLevel Level,
    string Title,
    string Subtitle,
    int StockfishSkillLevel,
    int SearchDepth,
    int MoveTimeMs,
    int MultiPvCount,
    double BlunderChance,
    bool DefaultHintsEnabled);