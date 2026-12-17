using SnakeArena.Network.Client;
using SnakeArena.Network.Rooms;

static void Check(bool success, string reason)
{
    if (!success) throw new Exception(reason);
}

static async Task ExpectRejection(Func<Task> action, string message)
{
    try { await action(); }
    catch (InvalidOperationException ex) when (ex.Message.Contains(message)) { return; }
    throw new Exception("Нет ожидаемого отказа: " + message);
}

// Меняется состав готовых игроков, хотя их количество остаётся тем же.
var clock = new TestClock();
var registry = new RoomRegistry(clock);
var a = registry.Create(new("А", "Тест", "влево"));
var code = a.Room.Code;
var b = registry.Join(new(code, "Б", "Тест", "влево"));
long revision = 0;
registry.SetReady(code, new(a.ParticipantId, true));
Check(registry.ReadUpdate(code, ref revision)!.Room.Participants[0].Ready, "Missing first ready state");
registry.SetReady(code, new(a.ParticipantId, false));
registry.SetReady(code, new(b.ParticipantId, true));
Check(registry.ReadUpdate(code, ref revision)?.Room.Participants is [{Ready: false}, {Ready: true}], "Stale ready flags");
Check(registry.ReadUpdate(code, ref revision) == null, "Duplicate lobby update");
var idle = registry.Create(new("В", "Тест", "влево"));
registry.SetReady(code, new(a.ParticipantId, true));
registry.Start(code, new(a.ParticipantId));
clock.Now = clock.Now.AddHours(2);
Check(registry.ActiveCodes().Contains(code), "Active game expired");
try { registry.Get(idle.Room.Code); throw new Exception("Abandoned lobby still exists"); }
catch (KeyNotFoundException) { }

var address = args.Length > 0 ? args[0] : "http://127.0.0.1:5055";
bool failStorage = args.Contains("--fail-storage");
using var first = new ArenaClient(address);
using var second = new ArenaClient(address);
var host = await first.CreateAsync("Игрок 1", "вперед(30)", algorithm: "Прямая");
code = host.Room.Code;
await ExpectRejection(() => second.JoinAsync(code, "игрок 1", "влево"), "занято");
await ExpectRejection(() => second.JoinAsync(code, "Б", "ошибка"), "Строка 1");
var guest = await second.JoinAsync(code, "Игрок 2", "вперед(30)");
Check(guest.Room.Participants.Count == 2, "В комнате нет двух участников.");
await ExpectRejection(() => second.StartAsync(code, guest.ParticipantId), "создатель");
await first.ReadyAsync(code, host.ParticipantId, true);
await ExpectRejection(() => first.StartAsync(code, host.ParticipantId), "готов");
await second.ReadyAsync(code, guest.ParticipantId, true);
var started = await first.StartAsync(code, host.ParticipantId);
Check(started.Started, "Матч не запущен.");
await ExpectRejection(() => second.JoinAsync(code, "В", "вправо"), "уже начался");

async Task<Guid> Observe(ArenaClient client, string room)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    int observedTick = -1;
    Guid? id = null;
    try
    {
        await client.WatchAsync(room, update =>
        {
            if (update.Snapshot is not { } snapshot) return;
            Check(snapshot.Tick >= observedTick && snapshot.Tick == update.Room.Tick &&
                snapshot.IsFinished == update.Room.Finished, "Комната и поле рассинхронизированы.");
            observedTick = snapshot.Tick;
            if (update.Result is not { } result) return;
            Check(snapshot.IsFinished && result.Ticks == observedTick && result.RoomCode == room, "Неверный итог.");
            Check(failStorage == (update.StorageWarning != null), "Неверный статус записи результата.");
            id = result.Id;
            timeout.Cancel();
        }, timeout.Token);
    }
    catch (OperationCanceledException) when (id != null) { }
    Console.WriteLine($"Room {room}: tick {observedTick}, result {id}.");
    return id ?? throw new Exception("Клиент не получил итог матча через WebSocket.");
}

var ids = await Task.WhenAll(Observe(first, code), Observe(second, code));
Check(ids[0] == ids[1], "Клиенты получили разные результаты.");
var history = await second.ListResultsAsync();
if (!failStorage)
    Check(history.Single(r => r.Id == ids[0]).Players.Any(p => p.AlgorithmName == "Прямая"), "Не сохранено название стратегии.");
else
    Check(!history.Any(r => r.Id == ids[0]), "Ожидалась ошибка записи.");

// Вторая комната проверяет работу игрового цикла после завершения первой.
var original = await first.CreateAsync("Первый", "влево");
code = original.Room.Code;
guest = await second.JoinAsync(code, "Второй", "влево\nвперед(10)");
var remaining = await first.LeaveAsync(code, original.ParticipantId);
Check(remaining.Participants.Single().Name == "Второй", "Выход участника не отражён в комнате.");
var returned = await first.JoinAsync(code, "Первый", "вперед(10)");
await first.ReadyAsync(code, returned.ParticipantId, true);
await second.ReadyAsync(code, guest.ParticipantId, true);
await second.StartAsync(code, guest.ParticipantId);
await Observe(second, code);
Console.WriteLine($"Network tests passed: two clients, readiness, roles, leave, rejoin, two games, storage failure = {failStorage}.");

sealed class TestClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => Now;
}
