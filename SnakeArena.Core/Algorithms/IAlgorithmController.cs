using SnakeArena.Core.Models;

namespace SnakeArena.Core.Algorithms;

public enum SnakeCommand { MoveForward, TurnLeft, TurnRight }

public enum CellKind { Empty, Wall, Obstacle, Food, Bonus, Snake }

// Движок создаёт карту клеток в начале каждого тика. Стратегия может только читать её.
public sealed class AlgorithmView
{
    private readonly CellKind[,] _cells;

    internal AlgorithmView(CellKind[,] cells, GridPoint head, Direction direction, int tick, bool headOn,
        IReadOnlyList<(GridPoint Head, Direction Direction, int Length)> players)
    {
        _cells = cells;
        Head = head;
        Direction = direction;
        Tick = tick;
        HeadOn = headOn;
        Players = players;
    }

    internal IReadOnlyList<(GridPoint Head, Direction Direction, int Length)> Players { get; }
    internal int Width => _cells.GetLength(0);
    internal int Height => _cells.GetLength(1);
    internal CellKind At(GridPoint p) =>
        p.X < 0 || p.Y < 0 || p.X >= Width || p.Y >= Height ? CellKind.Wall : _cells[p.X, p.Y];

    public GridPoint Head { get; }
    public Direction Direction { get; }
    public int Tick { get; }
    // Встречная змейка тоже движется прямо. При сохранении направлений головы поменяются клетками или попадут в одну клетку.
    public bool HeadOn { get; }
    public CellKind Inspect(Direction direction, int distance = 1)
    {
        if (distance is < 1 or > 8) throw new ArgumentOutOfRangeException(nameof(distance));
        var offset = direction.Offset();
        var p = new GridPoint(Head.X + offset.X * distance, Head.Y + offset.Y * distance);
        return At(p);
    }
}

// Стратегия получает обзор поля и выбирает одну команду на текущий тик.
public interface IAlgorithmController
{
    string Name { get; }
    SnakeCommand Decide(AlgorithmView view);
}
