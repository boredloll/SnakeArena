using System.Text;
using System.Text.Json;
using SnakeArena.Core.Statistics;

namespace SnakeArena.Core.Storage;

public sealed class JsonMatchResultStore(string directory, Action<string>? onSkipped = null) : IMatchResultStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public void Save(MatchResult result)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, result.Id.ToString("N") + ".json");
        if (File.Exists(path)) return;
        // Записываем полный JSON во временный файл. Итоговый файл публикуется одним перемещением.
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(result, Options), Encoding.UTF8);
            try { File.Move(temporary, path, false); }
            catch (IOException) when (File.Exists(path)) { /* Другой клиент уже сохранил этот матч. */ }
        }
        finally { File.Delete(temporary); }
    }

    public MatchResult? Get(Guid id)
    {
        var path = Path.Combine(directory, id.ToString("N") + ".json");
        return File.Exists(path) ? Read(path) : null;
    }

    public IReadOnlyList<MatchResult> List()
    {
        if (!Directory.Exists(directory)) return [];
        return Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
            .Select(Read).OfType<MatchResult>().OrderByDescending(r => r.FinishedAt).ToArray();
    }

    // Перед показом записи проверяем список игроков и цвета. История пропускает повреждённые записи.
    private MatchResult? Read(string path)
    {
        try
        {
            var match = JsonSerializer.Deserialize<MatchResult>(File.ReadAllText(path, Encoding.UTF8), Options);
            if (match is { Players.Count: >= 1 and <= 4 } && match.Id != Guid.Empty &&
                match.Players.All(p => p is not null && !string.IsNullOrWhiteSpace(p.Name) &&
                    p.ColorHex is { Length: 7 } color && color[0] == '#' && color.Skip(1).All(Uri.IsHexDigit)))
                return match;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            System.Diagnostics.Trace.TraceWarning("Ошибка чтения {0}: {1}", path, ex.Message);
        }
        onSkipped?.Invoke(Path.GetFileName(path));
        return null;
    }
}
