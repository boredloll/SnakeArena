using SnakeArena.Core.Models;

namespace SnakeArena.Core.Game;

public sealed class SnakeState
{
    private readonly List<GridPoint> _body;

    internal SnakeState(Guid id, string name, string colorHex, string algorithmName, GridPoint start, Direction direction)
    {
        Id = id;
        Name = name;
        ColorHex = colorHex;
        AlgorithmName = algorithmName;
        Direction = direction;
        _body = [start];
    }

    internal SnakeLook? Look { get; init; }
    public Guid Id { get; }
    public string Name { get; }
    public string ColorHex { get; }
    public string AlgorithmName { get; }
    public IReadOnlyList<GridPoint> Body => _body;
    public GridPoint Head => _body[0];
    public Direction Direction { get; internal set; }
    public int Length => _body.Count;
    public int Score { get; internal set; }
    public int TicksSurvived { get; internal set; }
    public int FoodEaten { get; internal set; }
    public int BonusesCollected { get; internal set; }
    public bool IsActive { get; internal set; } = true;
    public string EliminationReason { get; internal set; } = "—";

    // Голова хранится в начале списка. При росте хвост остаётся на месте, поэтому длина увеличивается.
    internal void Move(GridPoint next, bool grow)
    {
        _body.Insert(0, next);
        if (!grow) _body.RemoveAt(_body.Count - 1);
    }
}
