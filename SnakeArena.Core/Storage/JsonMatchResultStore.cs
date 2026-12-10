using System.Text;
using System.Text.Json;
using SnakeArena.Core.Statistics;

namespace SnakeArena.Core.Storage;

public sealed class JsonMatchResultStore(string directory) : IMatchResultStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public void Save(MatchResult result)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, result.Id.ToString("N") + ".json");
        if (File.Exists(path)) return;
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(result, Options), Encoding.UTF8);
        File.Move(temporary, path, false);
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
            .Select(Read).OrderByDescending(r => r.FinishedAt).ToArray();
    }

    private static MatchResult Read(string path) =>
        JsonSerializer.Deserialize<MatchResult>(File.ReadAllText(path, Encoding.UTF8), Options)
        ?? throw new InvalidDataException($"Пустой файл результата: {Path.GetFileName(path)}");
}
