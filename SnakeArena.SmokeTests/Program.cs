using SnakeArena.Core.Algorithms;
using SnakeArena.Core.Game;
using SnakeArena.Core.Models;
using SnakeArena.Core.Storage;
using SnakeArena.Core.Scripting;
using SnakeArena.Core.Statistics;

// При нарушении ожидаемого правила программа завершает проверку исключением.
static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

var skin = new SnakeLook(2, 1, 3, 2);
Check(new SnakeLook(-4, 77, 999, -1).Safe() == new SnakeLook(), "Invalid cosmetic IDs must fall back.");
var styled = new GameEngine(new ArenaSettings { ParticipantCount = 1, MaxTicks = 50 },
    [new Participant("Styled", "#FFFFFF", new CarefulController(), skin)]);
var styledFrame = styled.Snapshot();
Check(styledFrame.Snakes[0].Look == skin && styledFrame.Snakes[0].ColorHex == SnakeLook.Palette[2],
    "Style lost from snapshot.");
var styledResult = MatchResult.FromSnapshot(styledFrame with { IsFinished = true }, "Test");
var encodedStyle = System.Text.Json.JsonSerializer.Serialize(styledResult);
Check(System.Text.Json.JsonSerializer.Deserialize<MatchResult>(encodedStyle)!.Players.Single().Look == skin,
    "Style lost from history.");

var settings = new ArenaSettings { Width = 16, Height = 12, ParticipantCount = 2, MaxTicks = 50 };
var players = new[]
{
    new Participant("A", "#4FD8B0", new CarefulController()),
    new Participant("B", "#F5A86C", new WallFollowerController())
};
var game = new GameEngine(settings, players);
Check(game.Snapshot().Snakes.Count == 2, "Two snakes must spawn.");
Check(game.Snapshot().Food.Count >= 3, "Food must spawn.");
while (!game.IsFinished) game.Step();
Check(game.Tick <= settings.MaxTicks, "Tick limit must end the match.");
Check(game.Snapshot().Snakes.All(s => s.TicksSurvived <= game.Tick), "Survival count is invalid.");
var result = MatchResult.FromSnapshot(game.Snapshot(), "Тест");
var results = new JsonMatchResultStore(Path.Combine(AppContext.BaseDirectory, "match-results-test"));
results.Save(result);
Check(results.Get(result.Id)?.Winner == result.Winner, "Saved result could not be opened.");
Check(results.List().Any(r => r.Id == result.Id), "Saved result missing from history.");

var damaged = Directory.CreateTempSubdirectory("ArenaHistory-");
var history = new JsonMatchResultStore(damaged.FullName);
history.Save(result);
foreach (string content in new[] { "{", "{}", "null", """{"Players":[null]}""" })
    File.WriteAllText(Path.Combine(damaged.FullName, $"{Guid.NewGuid():N}.json"), content);
Check(history.List().Single().Id == result.Id, "One unreadable file hid valid history.");
var shared = result with { Id = Guid.NewGuid() };
Parallel.For(0, 12, _ => new JsonMatchResultStore(damaged.FullName).Save(shared));
Check(history.List().Count == 2 && !damaged.EnumerateFiles("*.tmp").Any(), "Concurrent result save failed.");
Console.WriteLine("History passed: damaged files isolated, concurrent writes idempotent.");

var broken = new GameEngine(settings, [
    new Participant("Broken", "#4FD8B0", new BrokenController()),
    new Participant("Healthy", "#F5A86C", new CarefulController())
]);
broken.Step();
Check(broken.Snapshot().Snakes[0].EliminationReason == "Ошибка алгоритма", "Faulty controller must be isolated.");
Check(broken.Snapshot().Snakes[1].IsActive, "Healthy controller must continue.");

var path = Path.Combine(AppContext.BaseDirectory, "settings-test.json");
var store = new JsonSettingsStore(path);
store.Save(settings);
var restored = store.Load();
var badSettings = Path.Combine(damaged.FullName, "bad-settings.txt");
foreach (var content in new[] { """{"PlayerAlgorithms":null}""", """{"Obstacles":null}""",
                               """{"Obstacles":[{"X":2,"Y":2}]}""" })
{
    File.WriteAllText(badSettings, content);
    try
    {
        new JsonSettingsStore(badSettings).Load();
        throw new Exception("Invalid settings accepted: " + content);
    }
    catch (InvalidDataException) { }
}
Check(restored.Width == 16 && restored.ParticipantCount == 2 &&
      restored.PlayerAlgorithms.SequenceEqual(settings.PlayerAlgorithms), "Settings round trip failed.");

var parser = new ScriptParser();
var parsed = parser.Parse("вперед(2)\nвправо\nповторить(2)\nвперед(1)\nконец");
Check(parsed.Program is not null && parsed.Diagnostics.Count == 0, "Valid script must parse.");
Check(parser.Parse("вперед(x)").Diagnostics.Count == 1, "Invalid script must report a diagnostic.");
var library = new ScriptStorage(Path.Combine(AppContext.BaseDirectory, "script-library-test"));
foreach (string name in new[] { "con", "com1.test", "lpt2", "NUL", "..", "a/b", new string('a', 250) })
{
    try { library.LoadNamed(name); throw new Exception($"Invalid name accepted: {name}"); }
    catch (ArgumentException) { }
}
Check(parser.Parse("повторить(2)\nповторить(3)\nнеизвестно").Diagnostics[0].Line == 1,
    "Show the earliest script error first.");
library.Save("Маршрут", "вперед(2)\nвправо");
Check(library.ListNames().Contains("Маршрут"), "Saved algorithm missing from library.");
var savedProgram = parser.Parse(library.LoadNamed("Маршрут")).Program
    ?? throw new Exception("Saved algorithm could not be parsed.");
var scriptMatch = new GameEngine(settings, [
    new Participant("Script A", "#4FD8B0", new ScriptController("Маршрут", savedProgram)),
    new Participant("Script B", "#F5A86C", new ScriptController("Маршрут", savedProgram))
]);
scriptMatch.Step();
scriptMatch.Step();
Check(scriptMatch.Snapshot().Snakes[0].Direction == Direction.Right &&
      scriptMatch.Snapshot().Snakes[1].Direction == Direction.Left,
    "Scripts must maintain independent progress through forward(2).");
scriptMatch.Step();
Check(scriptMatch.Snapshot().Snakes[0].Direction == Direction.Down &&
      scriptMatch.Snapshot().Snakes[1].Direction == Direction.Up,
    "Saved algorithm was not executed independently for each snake.");
foreach (string source in new[] { "", "# комментарий", "повторить(3)\nконец\nвправо", "вперед(0)", "влево\nконец" })
    Check(parser.Parse(source).Program is null, $"Invalid source accepted: {source}");

var patrol = parser.Parse("если препятствие спереди\nвперед(1)").Program!;
var straight = parser.Parse("вперед(100)").Program!;
var soloSettings = settings.Copy();
soloSettings.ParticipantCount = 1;
var solo = new GameEngine(soloSettings, [new Participant("Прямая", "#00ffaa", new ScriptController("Прямая", straight))]);
while (!solo.IsFinished) solo.Step();
Check(solo.Tick < soloSettings.MaxTicks, "Training continued after elimination.");

GameEngine Scenario(string source, params GridPoint[] blocks)
{
    var options = soloSettings.Copy();
    options.Obstacles = [.. blocks];
    var parsedSource = parser.Parse(source);
    Check(parsedSource.Program is not null, string.Join("; ", parsedSource.Diagnostics));
    return new GameEngine(options, [new Participant("Тест", "#00ffaa", new ScriptController("Тест", parsedSource.Program!))]);
}

foreach (string invalid in new[]
{
    "если еда слева то\nвлево", "иначе\nвправо", "если стена справа 9 то\nвлево\nконец",
    "если свободно спереди то\nвправо\nиначе\nиначе\nконец", "если бонус то\nвлево\nконец",
    "если еда слева то\nвлево\nиначе\nконец", "если стена спереди то\nконец\nвлево"
}) Check(parser.Parse(invalid).Program is null, $"Bad branch accepted: {invalid}");

var nested = Scenario("""
    повторить(2)
        если препятствие спереди 2 и не стена спереди 2 то
            если свободно слева то
                влево
            иначе
                вправо
            конец
        иначе
            вперёд(1) # продолжаем на следующем тике
        конец
    конец
    вправо
    """, new GridPoint(4, 2));
Check(nested.Step().Snakes.Single().Body[0] == new GridPoint(2, 1), "Nested turn must consume one tick.");
Check(nested.Step().Snakes.Single().Body[0] == new GridPoint(2, 0), "Expected else on second iteration.");
Check(nested.Step().Snakes.Single().Body[0] == new GridPoint(3, 0), "Loop did not exit.");
var precedence = Scenario("если стена слева 3 или стена справа и стена спереди то\nвлево\nиначе\nвправо\nконец");
Check(precedence.Step().Snakes.Single().Direction == Direction.Up, "AND must precede OR.");
var noAction = Scenario("если стена спереди то\nвправо\nконец");
var stopped = noAction.Step().Snakes.Single();
Check(stopped.EliminationReason == "Нет команды движения" && stopped.Body[0] == new GridPoint(2, 2),
    "No movement may be invented.");
var collision = Scenario("вперед(2)", new GridPoint(3, 2));
Check(collision.Step().Snakes.Single().EliminationReason == "Столкновение с препятствием",
    "A scripted collision must not trigger automatic steering.");
var legacy = Scenario("если препятствие спереди\nвперед(1)", new GridPoint(3, 2));
Check(legacy.Step().Snakes.Single().Direction == Direction.Down, "Legacy right turn failed.");
var sensor = Scenario("если змейка слева то\nвлево\nиначе\nвправо\nконец");
Check(sensor.Step().Snakes.Single().Direction == Direction.Down, "Unexpected snake on empty field.");

// Через пять тиков головы смотрят друг на друга на строке y=5, расстояние между ними составляет восемь клеток.
var meet = parser.Parse("вправо\nвперед(2)\nвлево\nвперед(1)\nесли змейка спереди 8 то\nвлево\nиначе\nвправо\nконец").Program!;
var other = parser.Parse("вправо\nвперед(3)\nвлево\nвперед(1)").Program!;
var encounter = new GameEngine(settings, [
    new Participant("A", "#00ffaa", new ScriptController("A", meet)),
    new Participant("B", "#ffaa00", new ScriptController("B", other))
]);
for (int tick = 0; tick < 6; tick++) encounter.Step();
Check(encounter.Snapshot().Snakes[0].Direction == Direction.Up, "Failed to detect approaching snake.");

foreach (var (kind, points) in new[] { ("еда", 10), ("бонус", 25) })
{
    var source = parser.Parse($"если {kind} справа то\nвправо\nиначе\nвперед(1)\nконец").Program!;
    bool collected = false;
    for (int seed = 0; seed < 2000 && !collected; seed++)
    {
        var options = soloSettings.Copy();
        options.Seed = seed;
        var probe = new GameEngine(options, [new Participant("Проверка", "#00ffaa", new ScriptController(kind, source))]);
        var before = probe.Snapshot();
        if (!(kind == "еда" ? before.Food : before.Bonuses).Contains(new GridPoint(2, 3))) continue;
        var moved = probe.Step().Snakes.Single();
        collected = moved.Direction == Direction.Down && moved.Score == points;
        break;
    }
    Check(collected, $"Failed to detect {kind}.");
}
Console.WriteLine("Script branches, distance, loops, explicit movement and sensors passed.");

Direction FirstMove(string command, List<GridPoint> obstacles, GridPoint bonus, GridPoint? firstFood = null, GridPoint? secondFood = null)
{
    var arena = new ArenaSettings
    {
        ParticipantCount = 1, Obstacles = obstacles, Bonuses = [bonus],
        Food = [firstFood ?? new(2, 1), secondFood ?? new(10, 10), new(12, 10)]
    };
    var bot = new ScriptController(command, parser.Parse(command).Program!);
    var engine = new GameEngine(arena, [new Participant("Bot", "#00ffaa", bot)]);
    return engine.Step().Snakes.Single().Direction;
}
Check(FirstMove("вперед(100)\nсобирать", [], new(2, 3)) == Direction.Down,
    "A bonus should win when it is as close as an apple");
Check(FirstMove("вперед(100)\nсобирать", [], new(2, 4)) == Direction.Up,
    "A closer apple should outrank a bonus within scan range");
Check(FirstMove("вперед(100)\nсобирать", [], new(10, 9), secondFood: new(2, 3)) == Direction.Right,
    "Two equally close apples should leave the move to the script");
Check(FirstMove("вперед(100)\nсобирать", [], new(10, 9)) == Direction.Up,
    "Nearby food should interrupt forward(100) even when no bonus is in range");
Check(FirstMove("расти", [], new(2, 3)) == Direction.Down, "Automatic collection should prefer the equally close bonus with either command");
Check(FirstMove("собирать", [new(1, 3), new(3, 3), new(2, 4)], new(2, 3)) == Direction.Up,
    "Avoid a sealed bonus pocket");
Check(FirstMove("маневрировать", [new(4, 2)], new(10, 9)) == Direction.Right,
    "A threat two cells away must not trigger a maneuver");
Check(FirstMove("маневрировать", [new(3, 2), new(2, 3)], new(10, 9)) == Direction.Up,
    "An obstacle in the next cell requires a turn into the open side");
Check(FirstMove("собирать", [new(3, 2)], new(3, 3), new(11, 10)) == Direction.Down, "Route around a block");
Check(FirstMove("собирать", [], new(2, 7), firstFood: new(11, 10)) == Direction.Down,
    "An explicit collect command should follow a reward at the edge of the five-step scan");
Check(FirstMove("собирать", [], new(2, 8), firstFood: new(11, 10)) == Direction.Right,
    "An explicit collect command should keep moving straight when rewards are outside the scan");
Console.WriteLine("Route planner passed: reward, growth, pockets and detours.");

foreach (var builtIn in BuiltInScript.All)
{
    var program = parser.Parse(builtIn.Original).Program ?? throw new Exception($"Invalid example: {builtIn.Name}");
    for (int seed = 0; seed < 10; seed++)
    {
        var options = soloSettings.Copy();
        options.Seed = seed;
        var scripted = new GameEngine(options, [new Participant("A", "#00ffaa", new ScriptController(builtIn.Name, program))]);
        IAlgorithmController? reference = builtIn.Key switch
        {
            BuiltInScript.Careful => new CarefulController(),
            BuiltInScript.Wall => new WallFollowerController(),
            _ => null
        };
        var baseline = reference is null ? null : new GameEngine(options, [new Participant("A", "#00ffaa", reference)]);
        while (!scripted.IsFinished)
        {
            var actual = scripted.Step().Snakes.Single();
            Check(actual.EliminationReason != "Ошибка алгоритма" && actual.EliminationReason != "Нет команды движения" &&
                !actual.EliminationReason.Contains("лимит команд"), $"Execution error in {builtIn.Name}");
            if (baseline == null) continue;
            var expected = baseline.Step().Snakes.Single();
            Check(actual.Body.SequenceEqual(expected.Body) && actual.Direction == expected.Direction &&
                actual.Score == expected.Score && actual.IsActive == expected.IsActive,
                $"Original controller and script disagree: {builtIn.Name}, tick {scripted.Tick}");
        }
    }
}
Console.WriteLine("Built-in scripts passed: all examples, 10 seeds each, original controller parity.");

CollisionTests.Run();

int scored = 0, early = 0, draws = 0;
for (int count = 2; count <= 4; count++)
for (int seed = 0; seed < 20; seed++)
{
    var options = settings.Copy();
    options.Seed = seed;
    options.ParticipantCount = count;
    var roster = Enumerable.Range(0, count).Select(i =>
        new Participant($"Игрок {i + 1}", "#00ffaa",
            new ScriptController("Скрипт", seed % 2 == 0 && i == 0 ? straight : patrol))).ToArray();
    var arena = new GameEngine(options, roster);
    while (!arena.IsFinished && arena.Tick < options.MaxTicks) arena.Step();
    var standings = MatchResult.FromSnapshot(arena.Snapshot(), "Локальный матч");
    Check(standings.Players.Count == count, "Lost participant.");
    Check(standings.Players.All(p => p.EliminationReason != "Ошибка алгоритма"), "Script failed during match.");
    if (standings.Players.Any(p => p.Score > 0)) scored++;
    if (standings.Ticks < options.MaxTicks) early++;
    if (standings.Players[1].Place == 1)
    {
        Check(standings.Winner == "Ничья", "Equal leaders must share first place.");
        draws++;
    }
}
Check(scored > 0 && early > 0 && draws > 0, "Missing tournament coverage.");
Console.WriteLine($"60 local matches: {scored} with points, {early} early finishes, {draws} draws.");

Console.WriteLine("Smoke tests passed: simulation, algorithm isolation, JSON settings, saved scripts.");

sealed class BrokenController : IAlgorithmController
{
    public string Name => "Broken";
    public SnakeCommand Decide(AlgorithmView view) => throw new InvalidOperationException("test");
}
