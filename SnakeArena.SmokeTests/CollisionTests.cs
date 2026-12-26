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
        // Через девять ходов головы смотрят друг на друга на строке y=6, в клетках x=7 и x=8 или x=9.
        const string approach = "вправо\nвперед(3)\nвлево\nвперед(4)\n";
        var strategies = new[] { "Осторожный", "Обход стены" };
        foreach (int width in new[] { 16, 17 })
        foreach (var first in strategies)
        foreach (var second in strategies)
        foreach (bool grow in new[] { false, true })
        {
            var settings = new ArenaSettings { Width = width, Height = 13, ParticipantCount = 2,
                Food = [new(1,1), new(1,2), new(1,3)], Bonuses = [new(1,4)] };
            if (grow) settings.Food.Add(new(3,6));
            var game = new GameEngine(settings, [Player("A", approach + Read(first)), Player("B", approach + Read(second))]);
            for (int tick = 0; tick < 10; ++tick) game.Step();
            var final = game.Snapshot();
            Check(final.IsFinished && final.Tick == 10 && final.Snakes[0].IsActive == grow &&
                !final.Snakes[1].IsActive && final.Snakes[1].EliminationReason.StartsWith("Лобовое столкновение"),
                $"Head-on missed: {first} / {second}, width={width}, grow={grow}, " +
                $"directions={final.Snakes[0].Direction}/{final.Snakes[1].Direction}");
        }
        // Тело, повёрнутая поперёк голова и блок между головами не считаются встречей.
        SnakeSnapshot AfterApproach(string script, string other, bool obstacle = false, bool body = false, int width = 17)
        {
            var options = new ArenaSettings { Width = width, Height = body ? 12 : 13, ParticipantCount = 2,
                Food = [new(1,1), new(1,2), new(1,3)], Bonuses = [new(1,4)] };
            if (obstacle) options.Obstacles.Add(new(8,6));
            if (body) options.Food.Add(new(12,9));
            var game = new GameEngine(options, [Player("A", approach + script), Player("B", other)]);
            for (int tick = 0; tick < 10; tick++) game.Step();
            return game.Snapshot().Snakes[0];
        }
        var careful = Read("Осторожный");
        var wall = Read("Обход стены");
        Check(AfterApproach(careful, approach + wall, obstacle: true).Direction == Direction.Up,
            "An obstacle between the heads must block the sensor");
        Check(AfterApproach(wall, approach + careful, obstacle: true).Direction == Direction.Down,
            "The wall follower lost its right turn");
        const string crossing = "вперед(5)\nвправо\nвперед(9)";
        foreach (var script in new[] { careful, wall })
        {
            foreach (var hitBody in new[] { false, true })
            {
                var hit = AfterApproach(script, crossing, body: hitBody, width: 16);
                Check(!hit.IsActive && hit.EliminationReason == "Столкновение с телом",
                    "An occupied cell ahead must cause a collision, not a detour");
            }

            // Выращиваем змейку до шести клеток и направляем её к своему телу, оставив свободный поворот влево.
            var loop = new ArenaSettings { Width = 16, Height = 12, MaxTicks = 50,
                Food = [new(3,2), new(4,2), new(5,2), new(5,3), new(5,4), new(1,1), new(1,2), new(1,3)] };
            var crash = Play(loop, Player("A", "вперед(3)\nвправо\nвперед(1)\nвправо\nвправо\n" + script));
            Check(crash.Tick == 8 && !crash.Snakes[0].IsActive &&
                crash.Snakes[0].EliminationReason == "Столкновение с собой", "Self hit was avoided");
        }
        Check(AfterApproach(careful, crossing).Direction == Direction.Right,
            "A perpendicular opponent two cells away is not head-on");
        Check(AfterApproach(wall, crossing).Direction == Direction.Down,
            "A passing head must not override a right turn");
        Check(AfterApproach("если встреча то\nвлево\nиначе\nвперед(1)\nконец", approach + careful).Direction == Direction.Up,
            "A custom algorithm must be allowed to dodge");
        Console.WriteLine("Head-on checks passed: 16 strategy/length/spacing combinations, obstacles, body, self, crossing and dodge.");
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
            // На поле нечётной ширины головы меняются клетками. Обе клетки оставляем без еды и бонусов.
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

        // На десятом тике все четыре змейки подходят к центру с разных сторон.
        Participant[] Roster() =>
        [
            Player("A", "вправо\nвперед(3)\nвлево\nвперед(5)"),
            Player("B", "вправо\nвперед(3)\nвлево\nвперед(5)"),
            Player("C", "вправо\nвперед(5)\nвлево\nвперед(3)"),
            Player("D", "вправо\nвперед(5)\nвлево\nвперед(3)")
        ];
        var arena = new ArenaSettings { Width = 17, Height = 13, MaxTicks = 50,
            Food = [new(1,1), new(1,2), new(1,3)], Bonuses = [new(1,4)] };
        // A и C встречаются в верхнем ряду. B целится в прежнюю клетку головы C, а D остаётся в игре.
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

        // A растёт вдоль верхнего ряда, а B сталкивается с её телом позади головы.
        arena.Food = [new(3,2), new(4,2), new(5,2), new(1,1), new(1,2), new(1,3)];
        var body = Play(arena, Player("A", "вперед(20)"), Player("B", "вперед(3)\nвправо\nвперед(10)"));
        Check(body.Snakes[0].IsActive && body.Snakes[1].EliminationReason == "Столкновение с телом", "Body collision");

        var self = Play(arena, Player("A", "вперед(3)\nвправо\nвправо\nвправо"));
        Check(self.Snakes[0].EliminationReason == "Столкновение с собой", "Self collision");
        Console.WriteLine("Collision tests passed: shared cell, swap, food, bonus, 3/4 heads, body, self.");
    }
}
