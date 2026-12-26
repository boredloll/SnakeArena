using SnakeArena.Core.Models;

namespace SnakeArena.Core.Algorithms;

// При свободном пути стратегия отдаёт предпочтение повороту направо. Перед змейкой она идёт прямо.
public sealed class WallFollowerController : IAlgorithmController
{
    public string Name => "Обход стены";
    public SnakeCommand Decide(AlgorithmView view)
    {
        if (view.HeadOn || view.Inspect(view.Direction) == CellKind.Snake) return SnakeCommand.MoveForward;
        if (view.Inspect(view.Direction.TurnRight()) is not (CellKind.Wall or CellKind.Obstacle)) return SnakeCommand.TurnRight;
        if (view.Inspect(view.Direction) is not (CellKind.Wall or CellKind.Obstacle)) return SnakeCommand.MoveForward;
        return SnakeCommand.TurnLeft;
    }
}

// Стратегия идёт прямо, пока впереди нет стены или блока, затем пробует обойти их слева.
public sealed class CarefulController : IAlgorithmController
{
    public string Name => "Осторожный";
    public SnakeCommand Decide(AlgorithmView view)
    {
        if (view.Inspect(view.Direction) is not (CellKind.Wall or CellKind.Obstacle)) return SnakeCommand.MoveForward;
        if (view.Inspect(view.Direction.TurnLeft()) is not (CellKind.Wall or CellKind.Obstacle)) return SnakeCommand.TurnLeft;
        return SnakeCommand.TurnRight;
    }
}
