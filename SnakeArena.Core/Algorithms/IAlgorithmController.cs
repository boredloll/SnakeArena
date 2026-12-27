using SnakeArena.Core.Models;

namespace SnakeArena.Core.Algorithms;

public enum SnakeCommand { MoveForward, TurnLeft, TurnRight }

public enum CellKind { Empty, Wall, Obstacle, Food, Bonus, Snake }
public enum ThreatKind { Wall, Obstacle, OwnBody, OpponentBody, OpponentHead }

// Движок создаёт карту клеток в начале каждого тика. Стратегия может только читать её.
public sealed class AlgorithmView
{
    public const int ScanRadius = 5;
    private readonly CellKind[,] _cells;

    internal AlgorithmView(CellKind[,] cells, GridPoint head, Direction direction, int tick, bool headOn,
        IReadOnlyList<(GridPoint Head, Direction Direction, int Length)> players,
        IReadOnlyList<GridPoint> ownBody)
    {
        _cells = cells;
        Head = head;
        Direction = direction;
        Tick = tick;
        HeadOn = headOn;
        Players = players;

        var nearby = new List<(GridPoint Position, CellKind Kind)>();
        var opponents = new List<(GridPoint Position, bool IsHead)>();
        var threats = new List<(GridPoint Position, ThreatKind Kind)>();
        for (int dy = -ScanRadius; dy <= ScanRadius; dy++)
        for (int dx = -ScanRadius; dx <= ScanRadius; dx++)
        {
            int distance = Math.Abs(dx) + Math.Abs(dy);
            if (distance == 0 || distance > ScanRadius) continue;

            var position = new GridPoint(head.X + dx, head.Y + dy);
            var kind = At(position);
            nearby.Add((position, kind));
            if (kind == CellKind.Snake)
            {
                bool isHead = players.Any(player => player.Head == position);
                if (isHead || !ownBody.Contains(position))
                {
                    opponents.Add((position, isHead));
                    threats.Add((position, isHead ? ThreatKind.OpponentHead : ThreatKind.OpponentBody));
                }
                else threats.Add((position, ThreatKind.OwnBody));
            }
            else if (kind == CellKind.Wall) threats.Add((position, ThreatKind.Wall));
            else if (kind == CellKind.Obstacle) threats.Add((position, ThreatKind.Obstacle));
        }
        NearbyCells = nearby.AsReadOnly();
        NearbyOpponents = opponents.AsReadOnly();
        NearbyThreats = threats.AsReadOnly();
    }

    internal IReadOnlyList<(GridPoint Head, Direction Direction, int Length)> Players { get; }
    internal int Width => _cells.GetLength(0);
    internal int Height => _cells.GetLength(1);
    internal CellKind At(GridPoint p) =>
        p.X < 0 || p.Y < 0 || p.X >= Width || p.Y >= Height ? CellKind.Wall : _cells[p.X, p.Y];

    public GridPoint Head { get; }
    public Direction Direction { get; }
    public int Tick { get; }
    public IReadOnlyList<(GridPoint Position, CellKind Kind)> NearbyCells { get; }
    public IReadOnlyList<(GridPoint Position, bool IsHead)> NearbyOpponents { get; }
    public IReadOnlyList<(GridPoint Position, ThreatKind Kind)> NearbyThreats { get; }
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
