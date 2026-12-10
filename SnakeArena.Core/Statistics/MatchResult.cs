using SnakeArena.Core.Game;

namespace SnakeArena.Core.Statistics;

public sealed record PlayerResult(
    int Place, string Name, string ColorHex, string AlgorithmName,
    int Score, int Length, int TicksSurvived, int FoodEaten,
    int BonusesCollected, bool Survived, string EliminationReason);

public sealed record MatchResult(
    Guid Id, DateTimeOffset FinishedAt, string Mode, string? RoomCode,
    int Width, int Height, int Ticks, IReadOnlyList<PlayerResult> Players)
{
    public string Winner => Players.Count == 0 ? "—" : Players[0].Name;

    public static MatchResult FromSnapshot(GameSnapshot snapshot, string mode, string? roomCode = null)
    {
        if (!snapshot.IsFinished) throw new ArgumentException("Матч ещё не завершён.", nameof(snapshot));
        var players = snapshot.Snakes
            .OrderByDescending(s => s.IsActive)
            .ThenByDescending(s => s.Score)
            .ThenByDescending(s => s.TicksSurvived)
            .ThenBy(s => s.Name, StringComparer.Ordinal)
            .Select((s, index) => new PlayerResult(index + 1, s.Name, s.ColorHex, s.AlgorithmName,
                s.Score, s.Length, s.TicksSurvived, s.FoodEaten, s.BonusesCollected,
                s.IsActive, s.EliminationReason))
            .ToArray();
        return new(Guid.NewGuid(), DateTimeOffset.UtcNow, mode, roomCode,
            snapshot.Width, snapshot.Height, snapshot.Tick, players);
    }
}
