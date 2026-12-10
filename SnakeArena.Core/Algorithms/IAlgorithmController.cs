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
    public CellKind Inspect(Direction direction)
    {
        var p = Head + direction.Offset();
        return p.X < 0 || p.Y < 0 || p.X >= _cells.GetLength(0) || p.Y >= _cells.GetLength(1)
            ? CellKind.Wall : _cells[p.X, p.Y];
    }
}

public interface IAlgorithmController
{
    string Name { get; }
    SnakeCommand Decide(AlgorithmView view);
}
