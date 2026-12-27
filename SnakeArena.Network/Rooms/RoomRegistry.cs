using SnakeArena.Core.Game;
using SnakeArena.Core.Models;
using SnakeArena.Core.Scripting;
using SnakeArena.Core.Statistics;
using SnakeArena.Network.Contracts;

namespace SnakeArena.Network.Rooms;

/// <summary>Серверный реестр комнат: скрипты и игровой цикл остаются на сервере.</summary>
public sealed class RoomRegistry(TimeProvider? timeProvider = null)
{
    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;
    private DateTimeOffset _nextCleanup;
    private readonly Dictionary<string, Room> _rooms = new(StringComparer.OrdinalIgnoreCase);
    // Одна блокировка синхронизирует HTTP-запросы, чтение через WebSocket и серверные тики.
    private readonly object _sync = new();
    private readonly ScriptParser _parser = new();

    public RoomJoinedDto Create(CreateRoomRequest request)
    {
        Validate(request.HostName, request.AlgorithmName, request.ScriptSource);
        lock (_sync)
        {
            string code;
            do code = Random.Shared.Next(100000, 1000000).ToString(); while (_rooms.ContainsKey(code));
            var id = Guid.NewGuid().ToString("N");
            var room = new Room(code, id, _clock.GetUtcNow());
            room.Players.Add(new Player(id, request.HostName.Trim(), request.AlgorithmName.Trim(), request.ScriptSource,
                request.TrackPresence ? _clock.GetUtcNow() : null, request.Look?.Safe()));
            _rooms[code] = room;
            return new(id, room.ToDto());
        }
    }

    public RoomJoinedDto Join(JoinRoomRequest request)
    {
        lock (_sync)
        {
            var room = Find(request.RoomCode);
            if (room.Finished) throw new InvalidOperationException("Матч завершён. Попросите код новой комнаты.");
            if (room.Game is not null) throw new InvalidOperationException("Матч уже начался. Подключиться нельзя. Дождитесь следующего раунда.");
            if (room.Players.Count >= room.Rules.Capacity) throw new InvalidOperationException("Комната заполнена.");
            Validate(request.ParticipantName, request.AlgorithmName, request.ScriptSource);
            if (room.Players.Any(p => p.Name.Equals(request.ParticipantName.Trim(), StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Имя участника уже занято.");
            var id = Guid.NewGuid().ToString("N");
            room.Players.Add(new Player(id, request.ParticipantName.Trim(), request.AlgorithmName.Trim(), request.ScriptSource,
                request.TrackPresence ? _clock.GetUtcNow() : null, request.Look?.Safe()));
            room.Revision++;
            return new(id, room.ToDto());
        }
    }

    // Старая комната сохраняет итог для клиентов, которые ещё его получают.
    // В новый раунд переходят только игроки, запросившие повторный матч.
    public RoomJoinedDto Rematch(string code, RematchRequest request)
    {
        lock (_sync)
        {
            var old = Find(code);
            if (!old.Published && old.Interruption == null) throw new InvalidOperationException("Матч ещё не завершён.");
            var p = old.Players.SingleOrDefault(p => p.Id == request.ParticipantId)
                ?? throw new KeyNotFoundException("Участник не найден.");
            if (old.Next is not { } next || !_rooms.TryGetValue(next.Code, out var current) || current != next)
            {
                var created = Create(new(p.Name, p.AlgorithmName, p.Source, p.LastSeen.HasValue, p.Look));
                old.Next = _rooms[created.Room.Code];
                old.Next.Rules = old.Rules;
                p.NextId = created.ParticipantId;
                return created with { Room = old.Next.ToDto() };
            }
            if (next.Game != null) throw new InvalidOperationException("Новый раунд уже начался.");
            if (next.Players.Any(x => x.Id == p.NextId)) return new(p.NextId!, next.ToDto());
            var joined = Join(new(next.Code, p.Name, p.AlgorithmName, p.Source, p.LastSeen.HasValue, p.Look));
            p.NextId = joined.ParticipantId;
            return joined;
        }
    }

    private static ArenaSettings Settings(MatchRules rules, int count) => new()
    {
        ParticipantCount = count, Width = rules.Width, Height = rules.Height,
        TickMilliseconds = rules.TickMilliseconds,
        MaxTicks = rules.MaxTicks == 0 ? 600 : rules.MaxTicks
    };

    public RoomStateDto Configure(string code, ConfigureRoomRequest request)
    {
        lock (_sync)
        {
            var room = Find(code);
            if (room.HostId != request.ParticipantId)
                throw new UnauthorizedAccessException("Настройки доступны только ведущему.");
            if (room.Game != null) throw new InvalidOperationException("После старта менять настройки нельзя.");
            var rules = request.Rules ?? throw new ArgumentException("Нет настроек матча.");
            if (Settings(rules, room.Players.Count).Error is { } error) throw new ArgumentException(error);
            if (rules.TickMilliseconds < 100) throw new ArgumentException("Интервал хода: от 100 до 1000 мс.");
            if (rules.Capacity is < 2 or > 4) throw new ArgumentException("В комнате может быть от 2 до 4 игроков.");
            if (rules.Capacity < room.Players.Count)
                throw new InvalidOperationException("В комнате уже больше игроков. Увеличьте число мест.");
            if (room.Rules != rules)
            {
                room.Rules = rules;
                // При изменении правил каждый участник подтверждает готовность заново.
                foreach (var player in room.Players) player.Ready = false;
                room.Revision++;
            }
            return room.ToDto();
        }
    }

    public RoomStateDto SetReady(string code, ReadyRequest request)
    {
        lock (_sync)
        {
            var room = Find(code);
            if (room.Game is not null) throw new InvalidOperationException("Матч уже начался.");
            var player = room.Players.FirstOrDefault(p => p.Id == request.ParticipantId)
                ?? throw new KeyNotFoundException("Участник не найден.");
            if (request.Ready && request.ExpectedRules != null && request.ExpectedRules != room.Rules)
                throw new InvalidOperationException("Настройки изменились. Подтвердите готовность заново.");
            if (player.Ready != request.Ready) room.Revision++;
            player.Ready = request.Ready;
            return room.ToDto();
        }
    }

    public RoomStateDto Leave(string code, LeaveRoomRequest request)
    {
        lock (_sync)
        {
            var room = Find(code);
            var player = room.PlayerById(request.ParticipantId);
            if (room.Game is not null)
            {
                room.Interrupt(player);
                return room.ToDto();
            }
            room.Players.Remove(player);
            if (room.Players.Count == 0) _rooms.Remove(code);
            else room.HostId = room.Players[0].Id;
            room.Revision++;
            return room.ToDto();
        }
    }

    public RoomStateDto Start(string code, StartRoomRequest request)
    {
        lock (_sync)
        {
            var room = Find(code);
            if (room.HostId != request.ParticipantId) throw new UnauthorizedAccessException("Матч может начать только создатель комнаты.");
            if (room.Game is not null) throw new InvalidOperationException("Матч уже начался.");
            if (room.Players.Count < 2 || room.Players.Any(p => !p.Ready))
                throw new InvalidOperationException("Нужно минимум два участника. Все должны быть готовы.");
            if (room.Players.Any(p => p.LastSeen.HasValue && p.Connection == null))
                throw new InvalidOperationException("Участник потерял связь. Дождитесь подключения.");
            string[] colors = ["#4FD8B0", "#F5A86C", "#8BA7FF", "#DE8CED"];
            // Для каждого игрока сервер создаёт собственный интерпретатор скрипта.
            var participants = room.Players.Select((p, i) =>
            {
                var parsed = _parser.Parse(p.Source);
                if (parsed.Program is null) throw new InvalidOperationException($"Алгоритм «{p.Name}»: {parsed.Diagnostics[0]}");
                return new Participant(p.Name, colors[i], new ScriptController(p.AlgorithmName, parsed.Program), p.Look);
            }).ToArray();
            room.Game = new GameEngine(Settings(room.Rules, participants.Length), participants, unlimited: room.Rules.MaxTicks == 0);
            room.NextStep = _clock.GetUtcNow().AddMilliseconds(room.Rules.TickMilliseconds);
            room.Revision++;
            return room.ToDto();
        }
    }

    public RoomStateDto Get(string code) { lock (_sync) return Find(code).ToDto(); }
    public GameSnapshot? Snapshot(string code) { lock (_sync) return Find(code).Snapshot(); }
    public GameSnapshot? Advance(string code, bool respectInterval = false)
    {
        lock (_sync)
        {
            var room = Find(code);
            if (room.Finished || room.Game == null) return null;
            if (respectInterval)
            {
                var now = _clock.GetUtcNow();
                if (now < room.NextStep) return null;
                room.NextStep = room.NextStep.AddMilliseconds(room.Rules.TickMilliseconds);
                // После задержки назначаем следующий ход от текущего времени, чтобы не выполнять тики подряд.
                if (room.NextStep <= now) room.NextStep = now.AddMilliseconds(room.Rules.TickMilliseconds);
            }
            var snapshot = room.Game?.Step();
            if (snapshot != null) room.Revision++;
            if (snapshot?.IsFinished == true && room.Result is null)
                room.Result = MatchResult.FromSnapshot(snapshot, "Сетевая игра", code);
            return snapshot;
        }
    }
    public MatchResult? Result(string code) { lock (_sync) return Find(code).Result; }

    // У каждого подключения свой идентификатор. Закрытие старого сокета
    // после переподключения не должно обрывать новое соединение.
    public Guid Connect(string code, string participantId)
    {
        lock (_sync)
        {
            var room = Find(code);
            var player = room.PlayerById(participantId);
            if (player.Connection != null) room.Interrupt(player);
            player.LastSeen = _clock.GetUtcNow();
            var connection = Guid.NewGuid();
            player.Connection = connection;
            return connection;
        }
    }

    public void Disconnect(string code, string participantId, Guid connection)
    {
        lock (_sync)
        {
            if (!_rooms.TryGetValue(code, out var room)) return;
            var player = room.Players.Find(p => p.Id == participantId);
            if (player == null || player.Connection != connection) return;
            player.Connection = null;
            room.Interrupt(player);
        }
    }

    // Состояние комнаты, поле и итог должны соответствовать одному тику.
    public RoomUpdate? ReadUpdate(string code, ref long revision, string? participantId = null, Guid? connection = null)
    {
        lock (_sync)
        {
            var room = Find(code);
            if (participantId != null)
            {
                var player = room.PlayerById(participantId);
                if (connection != null && connection != player.Connection)
                    throw new KeyNotFoundException("Соединение заменено.");
                if (player.LastSeen.HasValue) player.LastSeen = _clock.GetUtcNow();
            }
            // Номер версии позволяет отправлять клиенту только изменившееся состояние.
            if (revision == room.Revision) return null;
            revision = room.Revision;
            return new(room.ToDto(), room.Snapshot(), room.Published ? room.Result : null, room.StorageWarning);
        }
    }
    public void PublishResult(string code, string? warning)
    {
        lock (_sync)
        {
            var room = Find(code);
            room.StorageWarning = warning;
            room.Published = true;
            room.Revision++;
        }
    }
    public IReadOnlyList<string> ActiveCodes()
    {
        lock (_sync)
        {
            var now = _clock.GetUtcNow();
            if (now >= _nextCleanup)
            {
                _nextCleanup = now.AddSeconds(1);
                foreach (var room in _rooms.Values.Where(r => !r.Finished))
                {
                    if (room.Game != null)
                    {
                        var stale = room.Players.Find(p => p.LastSeen is { } seen && now - seen >= TimeSpan.FromSeconds(5));
                        if (stale != null) room.Interrupt(stale);
                        continue;
                    }
                    // В лобби сначала сбрасываем готовность. Место освобождается только при более долгом отсутствии связи.
                    foreach (var p in room.Players)
                    {
                        if (!p.Ready || p.LastSeen is not { } seen || now - seen < TimeSpan.FromSeconds(8)) continue;
                        p.Ready = false;
                        room.Revision++;
                    }
                    if (room.Players.RemoveAll(p => p.LastSeen is { } seen && now - seen >= TimeSpan.FromSeconds(35)) > 0)
                    {
                        if (room.Players.Count > 0) room.HostId = room.Players[0].Id;
                        room.Revision++;
                    }
                }
                // Активный поток WebSocket регулярно читает комнату даже в ожидании старта.
                var expired = _rooms.Values.Where(r => r.Players.Count == 0 || ((r.Game == null || r.Finished) &&
                    now - r.LastActivity >= TimeSpan.FromHours(1))).Select(r => r.Code).ToArray();
                foreach (var code in expired) _rooms.Remove(code);
            }
            return _rooms.Values.Where(r => r.Game != null && !r.Finished).Select(r => r.Code).ToArray();
        }
    }

    private Room Find(string code)
    {
        if (!_rooms.TryGetValue(code, out var room)) throw new KeyNotFoundException("Комната не найдена.");
        room.LastActivity = _clock.GetUtcNow();
        return room;
    }

    private void Validate(string name, string algorithm, string script)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 32) throw new ArgumentException("Имя должно содержать от 1 до 32 символов.");
        if (string.IsNullOrWhiteSpace(algorithm) || algorithm.Length > 255) throw new ArgumentException("Укажите название алгоритма до 255 символов.");
        if (script is null || script.Length > 10000) throw new ArgumentException("Алгоритм отсутствует или слишком длинный.");
        var parsed = _parser.Parse(script);
        if (parsed.Program is null) throw new ArgumentException(parsed.Diagnostics[0].ToString());
    }

    private sealed class Player(string id, string name, string algorithmName, string source, DateTimeOffset? seen, SnakeLook? look)
    {
        public SnakeLook? Look { get; } = look;
        public DateTimeOffset? LastSeen { get; set; } = seen;
        public Guid? Connection { get; set; }
        public string? NextId { get; set; }
        public string Id { get; } = id;
        public string Name { get; } = name;
        public string AlgorithmName { get; } = algorithmName;
        public string Source { get; } = source;
        public bool Ready { get; set; }
        public RoomParticipantDto ToDto() => new(Name, AlgorithmName, Ready, Look);
    }

    private sealed class Room(string code, string hostId, DateTimeOffset created)
    {
        public DateTimeOffset LastActivity { get; set; } = created;
        public string Code { get; } = code;
        public string HostId { get; set; } = hostId;
        public Room? Next { get; set; }
        public long Revision { get; set; } = 1;
        public List<Player> Players { get; } = [];
        public GameEngine? Game { get; set; }
        public MatchResult? Result { get; set; }
        public bool Published { get; set; }
        public string? StorageWarning { get; set; }
        public MatchRules Rules { get; set; } = new();
        public DateTimeOffset NextStep { get; set; }
        public string? Interruption { get; private set; }
        public bool Finished => Interruption != null || Game?.IsFinished == true;
        public Player PlayerById(string id) => Players.Find(p => p.Id == id)
            ?? throw new KeyNotFoundException("Участник не найден.");
        public void Interrupt(Player player)
        {
            if (Game == null || Finished) return;
            Interruption = $"Игрок «{player.Name}» отключился. Результат не засчитан.";
            Revision++;
        }
        public GameSnapshot? Snapshot() => Interruption == null ? Game?.Snapshot() : Game!.Snapshot() with { IsFinished = true };
        public RoomStateDto ToDto() => new(Code, Game is not null, Finished,
            Game?.Tick ?? 0, Players.Select(p => p.ToDto()).ToArray(), Revision, Interruption, Rules);
    }
}
