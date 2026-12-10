using SnakeArena.Core.Models;

namespace SnakeArena.Core.Algorithms;

public sealed class WallFollowerController : IAlgorithmController
{
    public string Name => "Обход стены";
    public SnakeCommand Decide(AlgorithmView view)
    {
        static bool Open(CellKind cell) => cell is CellKind.Empty or CellKind.Food or CellKind.Bonus;
        if (Open(view.Inspect(view.Direction.TurnRight()))) return SnakeCommand.TurnRight;
        if (Open(view.Inspect(view.Direction))) return SnakeCommand.MoveForward;
        return SnakeCommand.TurnLeft;
    }
}

public sealed class CarefulController : IAlgorithmController
{
    public string Name => "Осторожный";
    public SnakeCommand Decide(AlgorithmView view)
    {
        static bool Open(CellKind cell) => cell is CellKind.Empty or CellKind.Food or CellKind.Bonus;
        if (Open(view.Inspect(view.Direction))) return SnakeCommand.MoveForward;
        if (Open(view.Inspect(view.Direction.TurnLeft()))) return SnakeCommand.TurnLeft;
        return SnakeCommand.TurnRight;
    }
}
