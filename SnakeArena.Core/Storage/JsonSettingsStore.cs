using System.Text.Json;
using SnakeArena.Core.Models;

namespace SnakeArena.Core.Storage;

public sealed class JsonSettingsStore(string filePath) : ISettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public ArenaSettings Load()
    {
        // При первом запуске используются настройки по умолчанию.
        if (!File.Exists(filePath)) return new ArenaSettings();
        var settings = JsonSerializer.Deserialize<ArenaSettings>(File.ReadAllText(filePath, System.Text.Encoding.UTF8), Options)
            ?? throw new InvalidDataException("Файл настроек пуст.");
        if (settings.Error is { } error) throw new InvalidDataException(error);
        return settings;
    }

    public void Save(ArenaSettings settings)
    {
        if (settings.Error is { } error) throw new ArgumentException(error, nameof(settings));
        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        // Пишем во временный файл рядом с основным, чтобы при сбое записи сохранить прежние настройки.
        var temporary = $"{filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Options), System.Text.Encoding.UTF8);
            File.Move(temporary, filePath, true);
        }
        finally { File.Delete(temporary); }
    }
}
