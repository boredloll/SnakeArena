namespace SnakeArena.Core.Scripting;

// Встроенные стратегии выбираются по служебному ключу. Имя и описание используются в интерфейсе.
public sealed record BuiltInScript(string Key, string Name, string Description)
{
    public const string Careful = "built:careful";
    public const string Wall = "built:wall";

    public static IReadOnlyList<BuiltInScript> All { get; } =
    [
        new(Careful, "Осторожный", "Обходит только стены и блоки."),
        new(Wall, "Обход стены", "Держится справа. Перед змейкой идёт прямо."),
        new("built:collector", "Собиратель", "Ищет выгодный путь к еде и бонусам."),
        new("built:growth", "Тактик", "Растёт за счёт еды и уклоняется от встреч."),
        new("built:space", "Навигатор", "Ищет простор и пути выхода из ловушек."),
        new("built:square", "Квадрат", "Повторяет маршрут с четырьмя поворотами."),
        new("built:north", "Север", "Дуэль 30 × 22 · участник 1 против «Юга»."),
        new("built:south", "Юг", "Дуэль 30 × 22 · участник 2 против «Севера».")
    ];

    public string Original { get; } = ReadSource(Name);

    private static string ReadSource(string name)
    {
        using var stream = typeof(BuiltInScript).Assembly.GetManifestResourceStream(name + ".snake")
            ?? throw new InvalidOperationException($"Нет исходного кода «{name}».");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }
}
