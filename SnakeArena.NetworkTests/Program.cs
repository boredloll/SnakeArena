using SnakeArena.Core.Scripting;
using SnakeArena.Network.Client;
using SnakeArena.Network.Contracts;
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

// Проверяем, что при потере связи в лобби готовность сбрасывается, а место позже освобождается.
var live = registry.Create(new("Ведущий", "Тест", "влево", true));
var active = registry.Join(new(live.Room.Code, "Остался", "Тест", "влево", true));
var silent = registry.Join(new(live.Room.Code, "Без сети", "Тест", "влево", true));
registry.SetReady(live.Room.Code, new(silent.ParticipantId, true));
long seen = 0;
clock.Now = clock.Now.AddSeconds(10);
registry.ReadUpdate(live.Room.Code, ref seen, active.ParticipantId);
registry.ActiveCodes();
Check(!registry.Get(live.Room.Code).Participants.Last().Ready, "Missing connection still marked ready");
clock.Now = clock.Now.AddSeconds(28);
registry.ReadUpdate(live.Room.Code, ref seen, active.ParticipantId);
registry.ActiveCodes();
Check(registry.Get(live.Room.Code).Participants.Single().Name == "Остался", "Disconnected players still occupy lobby");
var replacement = registry.Join(new(live.Room.Code, "Ведущий", "Тест", "влево"));
registry.SetReady(live.Room.Code, new(active.ParticipantId, true));
registry.SetReady(live.Room.Code, new(replacement.ParticipantId, true));
var staleConnection = registry.Connect(live.Room.Code, active.ParticipantId);
registry.Connect(live.Room.Code, active.ParticipantId);
registry.Start(live.Room.Code, new(active.ParticipantId));
registry.Disconnect(live.Room.Code, active.ParticipantId, staleConnection);
Check(!registry.Get(live.Room.Code).Finished, "Old socket cancelled a replacement");
clock.Now = clock.Now.AddMinutes(2);
registry.ActiveCodes();
Check(registry.Get(live.Room.Code) is { Finished: true, Interruption: not null } &&
    registry.Advance(live.Room.Code) == null && registry.Result(live.Room.Code) == null, "Lost participant did not stop match");
Console.WriteLine("Presence passed: reconnect grace, ready reset, slot release, host transfer, running match.");

var address = args.Length > 0 ? args[0] : "http://127.0.0.1:5055";
bool failStorage = args.Contains("--fail-storage");
async Task<Task> Listen(ArenaClient client, RoomJoinedDto seat, CancellationToken token, Action<RoomUpdate>? observe = null)
{
    var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var watch = client.WatchAsync(seat.Room.Code, update =>
    {
        observe?.Invoke(update);
        opened.TrySetResult();
    }, token, seat.ParticipantId);
    await Task.WhenAny(opened.Task, watch).WaitAsync(TimeSpan.FromSeconds(7));
    if (!opened.Task.IsCompleted) { await watch; throw new Exception("No room stream"); }
    return watch;
}

using var first = new ArenaClient(address);
using var second = new ArenaClient(address);
// И выход через кнопку, и потеря связи участника должны завершать матч для всех.
foreach (bool drop in new[] { false, true })
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    using var lost = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
    if (drop && args.Contains("--lobby-only")) await Task.Delay(2000);
    var ownerSeat = await first.CreateAsync("Ведущий", "вперед(30)\nсобирать\nрасти\nманеврировать");
    string room = ownerSeat.Room.Code;
    var visitor = await second.JoinAsync(room, "Гость", "вперед(30)");
    RoomUpdate? last = null;
    var ownerStream = await Listen(first, ownerSeat, timeout.Token, update => last = update);
    var visitorStream = await Listen(second, visitor, lost.Token);
    var rules = new MatchRules(36, 24, 0, 250, drop ? 4 : 2);
    await ExpectRejection(() => second.ConfigureAsync(room, visitor.ParticipantId, rules), "только ведущему");
    await ExpectRejection(() => first.ConfigureAsync(room, ownerSeat.ParticipantId, rules with { Width = 1 }), "Ширина");
    await first.ReadyAsync(room, ownerSeat.ParticipantId, true);
    var changed = await first.ConfigureAsync(room, ownerSeat.ParticipantId, rules);
    Check(changed.Rules == rules && changed.Participants.All(p => !p.Ready), "Wrong lobby rules or readiness");
    var otherStreams = new List<Task>();
    var others = new List<RoomUpdate>();
    for (int i = 2; i < rules.Capacity; i++)
    {
        var extra = second;
        var seat = await extra.JoinAsync(room, $"Участник {i + 1}", "вперед(30)");
        otherStreams.Add(await Listen(extra, seat, timeout.Token, update =>
        {
            if (update.Room.Interruption != null) lock (others) others.Add(update);
        }));
        await extra.ReadyAsync(room, seat.ParticipantId, true);
    }
    await ExpectRejection(() => second.JoinAsync(room, "Лишний", "влево"), "заполнена");
    if (drop) await ExpectRejection(() => first.ConfigureAsync(room, ownerSeat.ParticipantId,
        rules with { Capacity = 2 }), "больше игроков");
    await ExpectRejection(() => second.ReadyAsync(room, visitor.ParticipantId, true, expectedRules: new()), "изменились");
    await first.ReadyAsync(room, ownerSeat.ParticipantId, true);
    await second.ReadyAsync(room, visitor.ParticipantId, true);
    await first.StartAsync(room, ownerSeat.ParticipantId);
    await ExpectRejection(() => first.ConfigureAsync(room, ownerSeat.ParticipantId, rules), "После старта");
    await ExpectRejection(() => second.JoinAsync(room, "Поздний", "влево"), "Подключиться нельзя");
    await Task.Delay(400, timeout.Token);
    if (drop)
    {
        lost.Cancel();
        try { await visitorStream; } catch (OperationCanceledException) { }
        catch (System.Net.WebSockets.WebSocketException) { }
    }
    else
    {
        await second.LeaveAsync(room, visitor.ParticipantId);
        await visitorStream;
    }
    await ownerStream;
    await Task.WhenAll(otherStreams);
    Check(others.Count == rules.Capacity - 2 && others.All(x => x.Room.Tick == last?.Room.Tick &&
        x.Result == null && x.Room.Interruption == last?.Room.Interruption), "Not all players received the same interruption");
    Check(last is { Room.Finished: true, Room.Interruption: not null, Result: null,
        Snapshot: { Width: 36, Height: 24, IsFinished: true } } && last.Room.Interruption.Contains("Гость"),
        "Interrupted match continued or produced a winner");
    await ExpectRejection(() => second.JoinAsync(room, "Поздний", "влево"), "завершён");
    var fresh = await first.RematchAsync(room, ownerSeat.ParticipantId);
    Check(fresh.Room.Rules == rules && !fresh.Room.Started, "Rematch lost settings");
    await first.LeaveAsync(fresh.Room.Code, fresh.ParticipantId);
    Console.WriteLine($"PASS interrupted match, drop={drop}, permissions, rules, late join and rematch");
}
if (args.Contains("--lobby-only")) return;

// Подводим головы к соседним клеткам навстречу друг другу и сравниваем финальные кадры двух клиентов.
using (var duel = new CancellationTokenSource(TimeSpan.FromSeconds(12)))
{
    const string approach = "вправо\nвперед(3)\nвлево\nвперед(4)\n";
    string Strategy(string key) => approach + BuiltInScript.All.Single(item => item.Key == key).Original;
    var left = await first.CreateAsync("А", Strategy(BuiltInScript.Careful));
    var room = left.Room.Code;
    var right = await second.JoinAsync(room, "Б", Strategy(BuiltInScript.Wall));
    await first.ConfigureAsync(room, left.ParticipantId, new MatchRules(16, 13, 50, 100, 2));
    RoomUpdate? leftFrame = null, rightFrame = null;
    var leftStream = await Listen(first, left, duel.Token, update => leftFrame = update);
    var rightStream = await Listen(second, right, duel.Token, update => rightFrame = update);
    await first.ReadyAsync(room, left.ParticipantId, true);
    await second.ReadyAsync(room, right.ParticipantId, true);
    await first.StartAsync(room, left.ParticipantId);
    // Зритель подключается к заполненной комнате после старта и получает тот же итог.
    using var viewer = new ArenaClient(address);
    var liveRoom = await viewer.GetRoomAsync(room, duel.Token);
    Check(liveRoom.Started && liveRoom.Participants.Count == 2, "Spectator changed the roster");
    RoomUpdate? spectatorFrame = null;
    bool sawLiveBoard = false;
    var viewerStream = viewer.WatchAsync(room, update =>
    {
        spectatorFrame = update;
        if (update.Snapshot is { IsFinished: false, Tick: > 0 }) sawLiveBoard = true;
    }, duel.Token);
    await Task.WhenAll(leftStream, rightStream, viewerStream);
    Check(sawLiveBoard && spectatorFrame?.Result?.Id == leftFrame?.Result?.Id &&
        spectatorFrame?.Result?.Players.Count == 2, "Spectator missed live play or final result");
    Console.WriteLine("PASS spectator joined a full running match and received the final result");
    Check(leftFrame?.Result is { Ticks: 10 } result && rightFrame?.Result?.Id == result.Id &&
        result.Players.Any(p => p.EliminationReason.StartsWith("Лобовое столкновение")),
        "Clients disagreed on the head-on collision");
    Console.WriteLine("PASS server resolved a head-on collision at tick 10 for both clients");
}
using var duration = new CancellationTokenSource(TimeSpan.FromSeconds(55));
var chosenLook = new SnakeArena.Core.Game.SnakeLook(5, 2, 6, 1);
var host = await first.CreateAsync("Игрок 1", "вперед(30)", algorithm: "Прямая", look: chosenLook);
Check(host.Room.Participants.Single().Look == chosenLook, "Missing appearance in lobby");
code = host.Room.Code;
await ExpectRejection(() => second.JoinAsync(code, "игрок 1", "влево"), "занято");
await ExpectRejection(() => second.JoinAsync(code, "Б", "ошибка"), "Строка 1");
var guest = await second.JoinAsync(code, "Игрок 2", "вперед(30)");
Check(guest.Room.Participants.Count == 2, "В комнате нет двух участников.");
await ExpectRejection(() => second.StartAsync(code, guest.ParticipantId), "создатель");
await first.ReadyAsync(code, host.ParticipantId, true);
await ExpectRejection(() => first.StartAsync(code, host.ParticipantId), "готов");
await second.ReadyAsync(code, guest.ParticipantId, true);
await ExpectRejection(() => first.StartAsync(code, host.ParticipantId), "потерял связь");
var hostWatch = await Listen(first, host, duration.Token);
var guestWatch = await Listen(second, guest, duration.Token);
var started = await first.StartAsync(code, host.ParticipantId);
Check(started.Participants[0].Look == chosenLook, "Start lost appearance");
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
await Task.WhenAll(hostWatch, guestWatch);
var history = await second.ListResultsAsync();
if (!failStorage)
    Check(history.Single(r => r.Id == ids[0]).Players.Any(p => p.AlgorithmName == "Прямая" && p.Look == chosenLook), "Не сохранена стратегия или оформление.");
else
    Check(!history.Any(r => r.Id == ids[0]), "Ожидалась ошибка записи.");

var rematch = await second.RematchAsync(code, guest.ParticipantId);
var sameRequest = await second.RematchAsync(code, guest.ParticipantId);
Check(sameRequest.ParticipantId == rematch.ParticipantId, "Duplicate rematch request took two slots");
var next = await first.RematchAsync(code, host.ParticipantId);
Check(next.Room.Participants.Single(p => p.Name == "Игрок 1").Look == chosenLook, "Rematch lost appearance");
Check(next.Room.Code == rematch.Room.Code && code != next.Room.Code &&
    next.Room.Participants.Count == 2 && next.Room.Participants.All(p => !p.Ready), "Wrong rematch lobby");
Check(await Observe(first, code) == ids[0], "Rematch lost previous result");
await first.LeaveAsync(next.Room.Code, next.ParticipantId);
await second.LeaveAsync(next.Room.Code, rematch.ParticipantId);
Console.WriteLine("Rematch passed: shared new lobby, independent readiness, retry, retained result.");

// Вторая комната проверяет работу игрового цикла после завершения первой.
var original = await first.CreateAsync("Первый", "влево");
code = original.Room.Code;
guest = await second.JoinAsync(code, "Второй", "влево\nвперед(10)");
var remaining = await first.LeaveAsync(code, original.ParticipantId);
Check(remaining.Participants.Single().Name == "Второй", "Выход участника не отражён в комнате.");
var returned = await first.JoinAsync(code, "Первый", "вперед(10)");
await first.ReadyAsync(code, returned.ParticipantId, true);
await second.ReadyAsync(code, guest.ParticipantId, true);
var secondHost = await Listen(second, guest, duration.Token);
var secondGuest = await Listen(first, returned, duration.Token);
await second.StartAsync(code, guest.ParticipantId);
await Observe(second, code);
await Task.WhenAll(secondHost, secondGuest);
// Разрываем соединение в лобби и переподключаемся на то же место.
// Проверяем сигнал присутствия по WebSocket дольше восьмисекундного порога сброса готовности.
using var tracked = new ArenaClient(address, trackPresence: true);
var owner = await tracked.CreateAsync("Ведущий", "влево");
code = owner.Room.Code;
await tracked.ReadyAsync(code, owner.ParticipantId, true);
using (var interrupt = new CancellationTokenSource(TimeSpan.FromSeconds(4)))
{
    bool seenLobby = false;
    try
    {
        await tracked.WatchAsync(code, update =>
        {
            seenLobby = update.Room.Participants.Single().Ready;
            interrupt.Cancel();
        }, interrupt.Token, owner.ParticipantId);
    }
    catch (OperationCanceledException) when (seenLobby) { }
    Check(seenLobby, "No lobby before interruption");
}

using (var wait = new CancellationTokenSource(TimeSpan.FromSeconds(18)))
{
    var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var watch = tracked.WatchAsync(code, update =>
    {
        if (update.Room.Participants[0].Ready) connected.TrySetResult();
    }, wait.Token, owner.ParticipantId);
    await connected.Task.WaitAsync(wait.Token);
    await Task.Delay(TimeSpan.FromSeconds(10), wait.Token);
    var seats = await Task.WhenAll(Enumerable.Range(1, 3).Select(i =>
        second.JoinAsync(code, $"Гость {i}", "вперед(30)")));
    var full = seats.MaxBy(p => p.Room.Revision)!.Room;
    Check(full.Participants.Count == 4 && full.Participants[0].Ready, "Lost idle player on reconnect");
    await ExpectRejection(() => second.JoinAsync(code, "Пятый", "влево"), "заполнена");
    var guestStreams = await Task.WhenAll(seats.Select(p => Listen(second, p, wait.Token)));
    foreach (var seat in seats) await second.ReadyAsync(code, seat.ParticipantId, true);
    await tracked.StartAsync(code, owner.ParticipantId);
    var four = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Observe(first, code)));
    await watch;
    await Task.WhenAll(guestStreams);
    Check(four.Distinct().Count() == 1, "Four observers received different results");
}
Console.WriteLine("Reconnection passed: interrupted stream, idle heartbeat, four players, fifth rejected, shared result.");
Console.WriteLine($"Network tests passed: two clients, readiness, roles, leave, rejoin, head-on collision, storage failure = {failStorage}.");

sealed class TestClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => Now;
}
