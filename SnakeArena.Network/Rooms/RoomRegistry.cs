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
                request.TrackPresence ? _clock.GetUtcNow() : null));
            _rooms[code] = room;
            return new(id, room.ToDto());
        }
    }

    public RoomJoinedDto Join(JoinRoomRequest request)
    {
        Validate(request.ParticipantName, request.AlgorithmName, request.ScriptSource);
        lock (_sync)
        {
            var room = Find(request.RoomCode);
            if (room.Game is not null) throw new InvalidOperationException("Матч уже начался.");
            if (room.Players.Count >= 4) throw new InvalidOperationException("Комната заполнена.");
            if (room.Players.Any(p => p.Name.Equals(request.ParticipantName.Trim(), StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Имя участника уже занято.");
            var id = Guid.NewGuid().ToString("N");
            room.Players.Add(new Player(id, request.ParticipantName.Trim(), request.AlgorithmName.Trim(), request.ScriptSource,
                request.TrackPresence ? _clock.GetUtcNow() : null));
            room.Revision++;
            return new(id, room.ToDto());
        }
    }

    // Keep the old result available to slower clients. Only players who ask to
    // play again take a slot in the next lobby.
    public RoomJoinedDto Rematch(string code, RematchRequest request)
    {
        lock (_sync)
        {
            var old = Find(code);
            if (!old.Published || old.Result is null) throw new InvalidOperationException("Матч ещё не завершён.");
            var p = old.Players.SingleOrDefault(p => p.Id == request.ParticipantId)
                ?? throw new KeyNotFoundException("Участник не найден.");
            if (old.Next is not { } next || !_rooms.TryGetValue(next.Code, out var current) || current != next)
            {
                var created = Create(new(p.Name, p.AlgorithmName, p.Source, p.LastSeen.HasValue));
                old.Next = _rooms[created.Room.Code];
                p.NextId = created.ParticipantId;
                return created;
            }
            if (next.Game != null) throw new InvalidOperationException("Новый раунд уже начался.");
            if (next.Players.Any(x => x.Id == p.NextId)) return new(p.NextId!, next.ToDto());
            var joined = Join(new(next.Code, p.Name, p.AlgorithmName, p.Source, p.LastSeen.HasValue));
            p.NextId = joined.ParticipantId;
            return joined;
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
            if (room.Game is not null) throw new InvalidOperationException("Матч уже начался.");
            if (room.Players.RemoveAll(p => p.Id == request.ParticipantId) == 0)
                throw new KeyNotFoundException("Участник не найден.");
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
            string[] colors = ["#4FD8B0", "#F5A86C", "#8BA7FF", "#DE8CED"];
            var participants = room.Players.Select((p, i) =>
            {
                var parsed = _parser.Parse(p.Source);
                if (parsed.Program is null) throw new InvalidOperationException($"Алгоритм «{p.Name}»: {parsed.Diagnostics[0]}");
                return new Participant(p.Name, colors[i], new ScriptController(p.AlgorithmName, parsed.Program));
            }).ToArray();
            room.Game = new GameEngine(new ArenaSettings { ParticipantCount = participants.Length }, participants);
            room.Revision++;
            return room.ToDto();
        }
    }

    public RoomStateDto Get(string code) { lock (_sync) return Find(code).ToDto(); }
    public GameSnapshot? Snapshot(string code) { lock (_sync) return Find(code).Game?.Snapshot(); }
    public GameSnapshot? Advance(string code)
    {
        lock (_sync)
        {
            var room = Find(code);
            var snapshot = room.Game?.Step();
            if (snapshot != null) room.Revision++;
            if (snapshot?.IsFinished == true && room.Result is null)
                room.Result = MatchResult.FromSnapshot(snapshot, "Сетевая игра", code);
            return snapshot;
        }
    }
    public MatchResult? Result(string code) { lock (_sync) return Find(code).Result; }
    // Состояние комнаты, поле и итог должны соответствовать одному тику.
    public RoomUpdate? ReadUpdate(string code, ref long revision, string? participantId = null)
    {
        lock (_sync)
        {
            var room = Find(code);
            if (participantId != null)
            {
                var player = room.Players.FirstOrDefault(p => p.Id == participantId)
                    ?? throw new KeyNotFoundException("Участник покинул комнату.");
                if (player.LastSeen.HasValue) player.LastSeen = _clock.GetUtcNow();
            }
            if (revision == room.Revision) return null;
            revision = room.Revision;
            return new(room.ToDto(), room.Game?.Snapshot(), room.Published ? room.Result : null, room.StorageWarning);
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
                foreach (var room in _rooms.Values.Where(r => r.Game == null))
                {
                    // A brief outage must not remove the player or transfer ownership.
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
                var expired = _rooms.Values.Where(r => r.Players.Count == 0 || (r.Game is not { IsFinished: false } &&
                    now - r.LastActivity >= TimeSpan.FromHours(1))).Select(r => r.Code).ToArray();
                foreach (var code in expired) _rooms.Remove(code);
            }
            return _rooms.Values.Where(r => r.Game is { IsFinished: false }).Select(r => r.Code).ToArray();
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

    private sealed class Player(string id, string name, string algorithmName, string source, DateTimeOffset? seen)
    {
        public DateTimeOffset? LastSeen { get; set; } = seen;
        public string? NextId { get; set; }
        public string Id { get; } = id;
        public string Name { get; } = name;
        public string AlgorithmName { get; } = algorithmName;
        public string Source { get; } = source;
        public bool Ready { get; set; }
        public RoomParticipantDto ToDto() => new(Name, AlgorithmName, Ready);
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
        public RoomStateDto ToDto() => new(Code, Game is not null, Game?.IsFinished ?? false,
            Game?.Tick ?? 0, Players.Select(p => p.ToDto()).ToArray(), Revision);
    }
}
