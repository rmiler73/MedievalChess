using MedievalChess.Core.Models;

namespace MedievalChess.Engine;

public static class DifficultyPresets
{
    private static readonly IReadOnlyDictionary<DifficultyLevel, DifficultyProfile> Profiles =
        new Dictionary<DifficultyLevel, DifficultyProfile>
        {
            [DifficultyLevel.Page] = new(
                Level: DifficultyLevel.Page,
                Title: "Paź",
                Subtitle: "Dla 7-latka — gra łagodnie i wybacza błędy",
                StockfishSkillLevel: 0,
                SearchDepth: 1,
                MoveTimeMs: 180,
                MultiPvCount: 10,
                BlunderChance: 0.78,
                DefaultHintsEnabled: true),

            [DifficultyLevel.Squire] = new(
                Level: DifficultyLevel.Squire,
                Title: "Giermek",
                Subtitle: "Początkujący — zna podstawy, lecz czasem się myli",
                StockfishSkillLevel: 3,
                SearchDepth: 3,
                MoveTimeMs: 300,
                MultiPvCount: 5,
                BlunderChance: 0.42,
                DefaultHintsEnabled: true),

            [DifficultyLevel.Knight] = new(
                Level: DifficultyLevel.Knight,
                Title: "Rycerz",
                Subtitle: "Średniozaawansowany — solidny, wymagający rywal",
                StockfishSkillLevel: 8,
                SearchDepth: 7,
                MoveTimeMs: 550,
                MultiPvCount: 3,
                BlunderChance: 0.15,
                DefaultHintsEnabled: false),

            [DifficultyLevel.Castellan] = new(
                Level: DifficultyLevel.Castellan,
                Title: "Kasztelan",
                Subtitle: "Zaawansowany — bezlitosny strateg",
                StockfishSkillLevel: 15,
                SearchDepth: 13,
                MoveTimeMs: 1100,
                MultiPvCount: 1,
                BlunderChance: 0.0,
                DefaultHintsEnabled: false),

            [DifficultyLevel.King] = new(
                Level: DifficultyLevel.King,
                Title: "Król",
                Subtitle: "Arcymistrz — pełna potęga silnika",
                StockfishSkillLevel: 20,
                SearchDepth: 18,
                MoveTimeMs: 1800,
                MultiPvCount: 1,
                BlunderChance: 0.0,
                DefaultHintsEnabled: false)
        };

    public static IReadOnlyList<DifficultyProfile> All { get; } =
        Profiles.Values.OrderBy(p => p.Level).ToList();

    public static DifficultyProfile Get(DifficultyLevel level) =>
        Profiles.TryGetValue(level, out var profile)
            ? profile
            : Profiles[DifficultyLevel.Page];
}