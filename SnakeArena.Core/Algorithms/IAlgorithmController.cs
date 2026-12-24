using SnakeArena.Core.Models;

namespace SnakeArena.Core.Algorithms;

public enum SnakeCommand { MoveForward, TurnLeft, TurnRight }

public enum CellKind { Empty, Wall, Obstacle, Food, Bonus, Snake }

// The engine builds a fresh array each tick. Only Inspect exposes its contents.
public sealed class AlgorithmView
{
    private readonly CellKind[,] _cells;

    internal AlgorithmView(CellKind[,] cells, GridPoint head, Direction direction, int tick, bool headOn)
    {
        _cells = cells;
        Head = head;
        Direction = direction;
        Tick = tick;
        HeadOn = headOn;
    }

    public GridPoint Head { get; }
    public Direction Direction { get; }
    public int Tick { get; }
    // Both heads would collide if they continued straight for one tick.
    public bool HeadOn { get; }
    public CellKind Inspect(Direction direction, int distance = 1)
    {
        if (distance is < 1 or > 8) throw new ArgumentOutOfRangeException(nameof(distance));
        var offset = direction.Offset();
        var p = new GridPoint(Head.X + offset.X * distance, Head.Y + offset.Y * distance);
        return p.X < 0 || p.Y < 0 || p.X >= _cells.GetLength(0) || p.Y >= _cells.GetLength(1)
            ? CellKind.Wall : _cells[p.X, p.Y];
    }
}

public interface IAlgorithmController
{
    string Name { get; }
    SnakeCommand Decide(AlgorithmView view);
}
