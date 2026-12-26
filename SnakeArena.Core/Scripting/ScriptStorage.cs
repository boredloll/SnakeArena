using System.Text;

namespace SnakeArena.Core.Scripting;

public sealed class ScriptStorage(string directory)
{
    public IReadOnlyList<string> List() => Directory.Exists(directory)
        ? Directory.EnumerateFiles(directory, "*.snake", SearchOption.TopDirectoryOnly).OrderBy(x => x).ToArray()
        : [];

    public IReadOnlyList<string> ListNames() => List()
        .Select(Path.GetFileNameWithoutExtension).OfType<string>().ToArray();

    public void Save(string name, string source)
    {
        var path = PathFor(name);
        Directory.CreateDirectory(directory);
        // Сначала записываем текст во временный файл, затем заменяем им сохранённый скрипт.
        var temporary = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, source, Encoding.UTF8);
            File.Move(temporary, path, true);
        }
        finally { File.Delete(temporary); }
    }

    public string Load(string path) => File.ReadAllText(path, Encoding.UTF8);

    public string LoadNamed(string name) => File.ReadAllText(PathFor(name), Encoding.UTF8);

    private string PathFor(string name)
    {
        var safe = name.Trim();
        if (safe.Length > 249) throw new ArgumentException("Сократите название алгоритма до 249 символов.");
        string stem = safe.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (stem is "CON" or "NUL" or "PRN" or "AUX" or "CONIN$" or "CONOUT$" ||
            (stem.Length == 4 && stem[..3] is "COM" or "LPT" && "123456789¹²³".Contains(stem[3])))
            throw new ArgumentException("Это имя зарезервировано Windows. Введите другое название.");
        if (safe.Length == 0 || safe.EndsWith('.') || safe.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            safe.Contains('/') || safe.Contains('\\'))
            throw new ArgumentException("Введите имя без точек на конце и недопустимых символов.");
        return Path.Combine(directory, safe + ".snake");
    }
}
