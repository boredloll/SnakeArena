using SnakeArena.Core.Models;

namespace SnakeArena.Core.Game;

public sealed record SnakeSnapshot(
    Guid Id, string Name, string ColorHex, string AlgorithmName,
    IReadOnlyList<GridPoint> Body, Direction Direction, int Score,
    int TicksSurvived, int FoodEaten, int BonusesCollected,
    bool IsActive, string EliminationReason, SnakeLook? Look = null)
{
    public int Length => Body.Count;
}

// Снимок содержит координаты объектов и состояние участников, необходимые для показа одного кадра.
public sealed record GameSnapshot(
    int Width, int Height, int Tick, bool IsFinished,
    IReadOnlyList<GridPoint> Obstacles, IReadOnlyList<GridPoint> Food,
    IReadOnlyList<GridPoint> Bonuses, IReadOnlyList<SnakeSnapshot> Snakes);
