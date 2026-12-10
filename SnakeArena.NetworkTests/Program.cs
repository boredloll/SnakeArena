using SnakeArena.Network.Client;

var address = args.Length > 0 ? args[0] : "http://127.0.0.1:5055";
using var first = new ArenaClient(address);
using var second = new ArenaClient(address);
var host = await first.CreateAsync("Игрок 1", "вперед(30)");
var guest = await second.JoinAsync(host.Room.Code, "Игрок 2", "вперед(30)");
if (guest.Room.Participants.Count != 2) throw new Exception("В комнате нет двух участников.");
try
{
    await second.StartAsync(host.Room.Code, guest.ParticipantId);
    throw new Exception("Гость смог начать матч вместо ведущего.");
}
catch (InvalidOperationException ex) when (ex.Message.Contains("создатель")) { }
await first.ReadyAsync(host.Room.Code, host.ParticipantId, true);
await second.ReadyAsync(host.Room.Code, guest.ParticipantId, true);
var started = await first.StartAsync(host.Room.Code, host.ParticipantId);
if (!started.Started) throw new Exception("Матч не запущен.");
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
int observedTick = 0;
Guid? savedResultId = null;
try
{
    await second.WatchAsync(host.Room.Code, update =>
    {
        if (update.Snapshot is not null) observedTick = Math.Max(observedTick, update.Snapshot.Tick);
        if (update.Result is not null) { savedResultId = update.Result.Id; timeout.Cancel(); }
    }, timeout.Token);
}
catch (OperationCanceledException) when (savedResultId is not null) { }
if (savedResultId is null) throw new Exception("Клиент не получил итог матча через WebSocket.");
var history = await second.ListResultsAsync();
if (!history.Any(r => r.Id == savedResultId)) throw new Exception("Результат не сохранён на сервере.");
Console.WriteLine($"Network test passed: room {host.Room.Code}, tick {observedTick}, saved result {savedResultId}.");
