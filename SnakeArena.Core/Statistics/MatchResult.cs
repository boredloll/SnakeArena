using SnakeArena.Core.Game;

namespace SnakeArena.Core.Statistics;

public sealed record PlayerResult(
    int Place, string Name, string ColorHex, string AlgorithmName,
    int Score, int Length, int TicksSurvived, int FoodEaten,
    int BonusesCollected, bool Survived, string EliminationReason, SnakeLook? Look = null);

public sealed record MatchResult(
    Guid Id, DateTimeOffset FinishedAt, string Mode, string? RoomCode,
    int Width, int Height, int Ticks, IReadOnlyList<PlayerResult> Players)
{
    public string Winner => Players.Count == 0 ? "—" :
        Players.Count > 1 && Players[1].Place == 1 ? "Ничья" : Players[0].Name;

    public static MatchResult FromSnapshot(GameSnapshot snapshot, string mode, string? roomCode = null)
    {
        if (!snapshot.IsFinished) throw new ArgumentException("Матч ещё не завершён.", nameof(snapshot));
        // При равном числе пройденных тиков совместное лобовое выбытие считается ничьей независимо от очков.
        static (bool Alive, int Ticks, bool TiedHeads, int Points) Rank(SnakeSnapshot snake)
        {
            bool tie = snake.EliminationReason == GameEngine.EqualHeads;
            return (snake.IsActive, snake.TicksSurvived, tie, tie ? 0 : snake.Score);
        }

        // Место определяет ранг. Имя задаёт порядок отображения при равном ранге.
        var ordered = snapshot.Snakes.OrderByDescending(Rank).ThenBy(s => s.Name, StringComparer.Ordinal).ToArray();
        var players = new PlayerResult[ordered.Length];
        for (int i = 0; i < ordered.Length; i++)
        {
            var s = ordered[i];
            int place = i > 0 && Rank(s) == Rank(ordered[i - 1]) ? players[i - 1].Place : i + 1;
            players[i] = new PlayerResult(place, s.Name, s.ColorHex, s.AlgorithmName,
                s.Score, s.Length, s.TicksSurvived, s.FoodEaten, s.BonusesCollected, s.IsActive, s.EliminationReason, s.Look);
        }
        return new(Guid.NewGuid(), DateTimeOffset.UtcNow, mode, roomCode,
            snapshot.Width, snapshot.Height, snapshot.Tick, players);
    }
}
