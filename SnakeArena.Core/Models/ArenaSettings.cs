using System.Text.Json.Serialization;

namespace SnakeArena.Core.Models;

public sealed class ArenaSettings
{
    public int Width { get; set; } = 30;
    public int Height { get; set; } = 22;
    public int ParticipantCount { get; set; } = 4;
    public int TickMilliseconds { get; set; } = 160;
    public int MaxTicks { get; set; } = 600;
    public int Seed { get; set; } = 42;
    public List<GridPoint> Obstacles { get; set; } = [];
    public List<GridPoint> Food { get; set; } = [];
    public List<GridPoint> Bonuses { get; set; } = [];
    public List<string> PlayerAlgorithms { get; set; } = ["built:careful", "built:wall", "built:careful", "built:wall"];

    // Ошибка вычисляется из текущих настроек и не сохраняется в JSON.
    [JsonIgnore]
    public string? Error => Obstacles is null || Food is null || Bonuses is null || PlayerAlgorithms is null
            ? "Отсутствуют списки объектов или алгоритмов." :
        Width is < 16 or > 80 ? "Ширина поля: от 16 до 80 клеток." :
        Height is < 12 or > 60 ? "Высота поля: от 12 до 60 клеток." :
        ParticipantCount is < 1 or > 4 ? "Количество участников: от 1 до 4." :
        TickMilliseconds is < 40 or > 1000 ? "Интервал тика: от 40 до 1000 мс." :
        MaxTicks is < 50 or > 10000 ? "Лимит: от 50 до 10 000 тиков." :
        Obstacles.Concat(Food).Concat(Bonuses).Any(p => p.X < 0 || p.X >= Width || p.Y < 0 || p.Y >= Height)
            ? "Объект расположен за пределами поля." :
        Starts().Take(ParticipantCount).Any(Obstacles.Contains) ? "Начальная клетка змейки занята препятствием." : null;

    internal GridPoint[] Starts() =>
        [new(2, 2), new(Width - 3, Height - 3), new(Width - 3, 2), new(2, Height - 3)];

    // Копируем списки отдельно, чтобы правки настроек не меняли уже начатый матч.
    public ArenaSettings Copy() => new()
    {
        Width = Width, Height = Height, ParticipantCount = ParticipantCount,
        TickMilliseconds = TickMilliseconds, MaxTicks = MaxTicks, Seed = Seed,
        Obstacles = [.. Obstacles], Food = [.. Food], Bonuses = [.. Bonuses],
        PlayerAlgorithms = [.. PlayerAlgorithms]
    };
}
