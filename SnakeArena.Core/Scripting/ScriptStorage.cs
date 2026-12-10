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
        Directory.CreateDirectory(directory);
        File.WriteAllText(PathFor(name), source, Encoding.UTF8);
    }

    public string Load(string path) => File.ReadAllText(path, Encoding.UTF8);

    public string LoadNamed(string name) => File.ReadAllText(PathFor(name), Encoding.UTF8);

    private string PathFor(string name)
    {
        var safe = string.Join("_", name.Trim().Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        if (string.IsNullOrWhiteSpace(safe) || safe is "." or "..")
            throw new ArgumentException("Имя алгоритма пусто или недопустимо.", nameof(name));
        return Path.Combine(directory, safe + ".snake");
    }
}
