using SnakeArena.Core.Algorithms;
using SnakeArena.Core.Game;
using SnakeArena.Core.Models;
using SnakeArena.Core.Storage;
using SnakeArena.Core.Scripting;
using SnakeArena.Core.Statistics;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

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
Check(restored.Width == 16 && restored.ParticipantCount == 2 &&
      restored.PlayerAlgorithms.SequenceEqual(settings.PlayerAlgorithms), "Settings round trip failed.");

var parser = new ScriptParser();
var parsed = parser.Parse("вперед(2)\nвправо\nповторить(2)\nвперед(1)\nконец");
Check(parsed.Program is not null && parsed.Diagnostics.Count == 0, "Valid script must parse.");
Check(parser.Parse("вперед(x)").Diagnostics.Count == 1, "Invalid script must report a diagnostic.");
var library = new ScriptStorage(Path.Combine(AppContext.BaseDirectory, "script-library-test"));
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
Console.WriteLine("Smoke tests passed: simulation, algorithm isolation, JSON settings, saved scripts.");

sealed class BrokenController : IAlgorithmController
{
    public string Name => "Broken";
    public SnakeCommand Decide(AlgorithmView view) => throw new InvalidOperationException("test");
}
