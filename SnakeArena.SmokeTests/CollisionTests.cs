using SnakeArena.Core.Game;
using SnakeArena.Core.Models;
using SnakeArena.Core.Scripting;
using SnakeArena.Core.Statistics;

internal static class CollisionTests
{
    private static void Check(bool ok, string description)
    {
        if (!ok) throw new Exception(description);
    }

    private static Participant Player(string name, string source)
    {
        var script = new ScriptParser().Parse(source).Program ?? throw new Exception(name);
        return new Participant(name, "#00ffaa", new ScriptController(name, script));
    }

    private static GameSnapshot Play(ArenaSettings settings, params Participant[] players)
    {
        settings.ParticipantCount = players.Length;
        var game = new GameEngine(settings, players);
        while (!game.IsFinished && game.Tick < 60) game.Step();
        Check(game.IsFinished, "Expected game to finish");
        return game.Snapshot();
    }

    public static void Run()
    {
        string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Examples", name + ".snake"));
        string north = Read("Север"), south = Read("Юг");
        foreach (int width in new[] { 30, 31 })
        foreach (int grow in new[] { 0, 1, 2 })
        {
            var options = new ArenaSettings
            {
                Width = width, Height = 22, MaxTicks = 50,
                Food = [new(1,1), new(1,2), new(1,3), new(15,10)],
                Bonuses = [new(2,4), new(1,4)]
            };
            // On the odd-width board the heads exchange cells, so keep both cells empty.
            if (width == 31) options.Food.Remove(new(15,10));
            if (grow == 1) options.Food.Add(new(2,3));
            if (grow == 2) options.Food.Add(new(width - 3,18));
            var final = Play(options, Player("Север", north), Player("Юг", south));
            var result = MatchResult.FromSnapshot(final, "Тест");
            Check(final.Tick == (width == 30 ? 21 : 22), "Wrong collision tick");
            Check(final.Snakes.Count(s => s.IsActive) == (grow == 0 ? 0 : 1), "Head-on survival");
            Check(result.Winner == (grow == 0 ? "Ничья" : grow == 1 ? "Север" : "Юг"), "Wrong head-on winner");
            if (width == 30)
                Check(final.Food.Contains(new(15,10)) == (grow == 0), "Contested food consumed incorrectly");
            if (grow != 0)
                Check(final.Snakes[grow - 1].Length == (width == 30 ? 3 : 2), "Wrong survivor growth");
        }

        // Approach the centre from all four sides on tick 10.
        Participant[] Roster() =>
        [
            Player("A", "вправо\nвперед(3)\nвлево\nвперед(5)"),
            Player("B", "вправо\nвперед(3)\nвлево\nвперед(5)"),
            Player("C", "вправо\nвперед(5)\nвлево\nвперед(3)"),
            Player("D", "вправо\nвперед(5)\nвлево\nвперед(3)")
        ];
        var arena = new ArenaSettings { Width = 17, Height = 13, MaxTicks = 50,
            Food = [new(1,1), new(1,2), new(1,3)], Bonuses = [new(1,4)] };
        // A and C meet on the top row. B crosses C's old head while D stays alive.
        arena.ParticipantCount = 4;
        var ongoing = new GameEngine(arena, [
            Player("A", "вперед(12)"),
            Player("B", "вправо\nвперед(7)\nвлево\nвперед(10)"),
            Player("C", "вправо\nвперед(12)"),
            Player("D", "повторить(10)\nвправо\nконец")
        ]);
        for (int i = 0; i < 6; i++) ongoing.Step();
        Check(!ongoing.IsFinished && ongoing.Snapshot().Snakes.Count(s => s.IsActive) == 2,
            "A draw between two heads must not end the other players' match.");
        for (int i = 0; i < 7; i++) ongoing.Step();
        var passer = ongoing.Snapshot().Snakes[1];
        Check(passer.IsActive && passer.Body[0] == new GridPoint(9, 2), "Eliminated body still blocks movement.");

        var four = Play(arena, Roster());
        Check(four.Tick == 10 && four.Snakes.All(s => !s.IsActive), "Four equal heads");
        arena.Food.Add(new(2,3));
        var three = Play(arena, Roster()[..3]);
        Check(three.Tick == 10 && three.Snakes.Single(s => s.IsActive).Name == "A", "Unique longest head");
        arena.Food.Add(new(14,9));
        var tied = MatchResult.FromSnapshot(Play(arena, Roster()), "Тест");
        Check(tied.Winner == "Ничья" && tied.Players.Count(p => p.Place == 1) == 2, "Two longest heads tied");

        // A grows along the top row. B moves into the neck, not into the new head.
        arena.Food = [new(3,2), new(4,2), new(5,2), new(1,1), new(1,2), new(1,3)];
        var body = Play(arena, Player("A", "вперед(20)"), Player("B", "вперед(3)\nвправо\nвперед(10)"));
        Check(body.Snakes[0].IsActive && body.Snakes[1].EliminationReason == "Столкновение с телом", "Body collision");

        var self = Play(arena, Player("A", "вперед(3)\nвправо\nвправо\nвправо"));
        Check(self.Snakes[0].EliminationReason == "Столкновение с собой", "Self collision");
        Console.WriteLine("Collision tests passed: shared cell, swap, food, bonus, 3/4 heads, body, self.");
    }
}
