using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MedievalChess.Core.Models;

namespace MedievalChess.Persistence;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string SettingsPath { get; }

    public SettingsService(string? customSettingsPath = null)
    {
        SettingsPath = customSettingsPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MedievalChess",
            "user_settings.json");
    }

    public GameSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath))
                return new GameSettings();

            string json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<GameSettings>(json, JsonOptions) ?? new GameSettings();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Błąd odczytu ustawień: {ex.Message}");
            return new GameSettings();
        }
    }

    public void Save(GameSettings settings)
    {
        try
        {
            string? dir = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string json = JsonSerializer.Serialize(settings, JsonOptions);
            string tempPath = SettingsPath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, SettingsPath, overwrite: true);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Błąd zapisu ustawień: {ex.Message}");
        }
    }
}