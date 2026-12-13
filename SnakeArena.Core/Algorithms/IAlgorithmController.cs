using SnakeArena.Core.Models;

namespace SnakeArena.Core.Algorithms;

public enum SnakeCommand { MoveForward, TurnLeft, TurnRight }

public enum CellKind { Empty, Wall, Obstacle, Food, Bonus, Snake }

// A copied, read-only view. Controllers never receive the mutable world or another SnakeState.
public sealed class AlgorithmView
{
    private readonly CellKind[,] _cells;

    internal AlgorithmView(CellKind[,] cells, GridPoint head, Direction direction, int tick)
    {
        _cells = (CellKind[,])cells.Clone();
        Head = head;
        Direction = direction;
        Tick = tick;
    }

    public GridPoint Head { get; }
    public Direction Direction { get; }
    public int Tick { get; }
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
