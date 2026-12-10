using SnakeArena.Core.Game;
using SnakeArena.Core.Models;
using SnakeArena.Core.Scripting;
using SnakeArena.Core.Statistics;
using SnakeArena.Network.Contracts;

namespace SnakeArena.Network.Rooms;

/// <summary>Серверный реестр комнат: скрипты и игровой цикл остаются на сервере.</summary>
public sealed class RoomRegistry
{
    private readonly Dictionary<string, Room> _rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _sync = new();
    private readonly ScriptParser _parser = new();

    public RoomJoinedDto Create(CreateRoomRequest request)
    {
        Validate(request.HostName, request.ScriptSource);
        lock (_sync)
        {
            string code;
            do code = Random.Shared.Next(100000, 1000000).ToString(); while (_rooms.ContainsKey(code));
            var id = Guid.NewGuid().ToString("N");
            var room = new Room(code, id);
            room.Players.Add(new Player(id, request.HostName.Trim(), request.AlgorithmName.Trim(), request.ScriptSource));
            _rooms[code] = room;
            return new(id, room.ToDto());
        }
    }

    public RoomJoinedDto Join(JoinRoomRequest request)
    {
        Validate(request.ParticipantName, request.ScriptSource);
        lock (_sync)
        {
            var room = Find(request.RoomCode);
            if (room.Game is not null) throw new InvalidOperationException("Матч уже начался.");
            if (room.Players.Count >= 4) throw new InvalidOperationException("Комната заполнена.");
            if (room.Players.Any(p => p.Name.Equals(request.ParticipantName.Trim(), StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Имя участника уже занято.");
            var id = Guid.NewGuid().ToString("N");
            room.Players.Add(new Player(id, request.ParticipantName.Trim(), request.AlgorithmName.Trim(), request.ScriptSource));
            return new(id, room.ToDto());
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
            player.Ready = request.Ready;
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
                throw new InvalidOperationException("Для запуска нужны минимум два готовых участника.");
            string[] colors = ["#4FD8B0", "#F5A86C", "#8BA7FF", "#DE8CED"];
            var participants = room.Players.Select((p, i) =>
            {
                var parsed = _parser.Parse(p.Source);
                if (parsed.Program is null) throw new InvalidOperationException($"Алгоритм «{p.Name}»: {parsed.Diagnostics[0]}");
                return new Participant(p.Name, colors[i], new ScriptController(p.AlgorithmName, parsed.Program));
            }).ToArray();
            room.Game = new GameEngine(new ArenaSettings { ParticipantCount = participants.Length }, participants);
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
            if (snapshot?.IsFinished == true && room.Result is null)
                room.Result = MatchResult.FromSnapshot(snapshot, "Сетевая игра", code);
            return snapshot;
        }
    }
    public MatchResult? Result(string code) { lock (_sync) return Find(code).Result; }
    public MatchResult? PublishedResult(string code)
    {
        lock (_sync) { var room = Find(code); return room.ResultSaved ? room.Result : null; }
    }
    public void MarkResultSaved(string code) { lock (_sync) Find(code).ResultSaved = true; }
    public IReadOnlyList<string> ActiveCodes() { lock (_sync) return _rooms.Values.Where(r => r.Game is { IsFinished: false }).Select(r => r.Code).ToArray(); }

    private Room Find(string code) => _rooms.TryGetValue(code, out var room)
        ? room : throw new KeyNotFoundException("Комната не найдена.");

    private void Validate(string name, string script)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 32) throw new ArgumentException("Имя должно содержать от 1 до 32 символов.");
        if (script is null || script.Length > 10000) throw new ArgumentException("Алгоритм отсутствует или слишком длинный.");
        var parsed = _parser.Parse(script);
        if (parsed.Program is null) throw new ArgumentException(parsed.Diagnostics[0].ToString());
    }

    private sealed class Player(string id, string name, string algorithmName, string source)
    {
        public string Id { get; } = id;
        public string Name { get; } = name;
        public string AlgorithmName { get; } = algorithmName;
        public string Source { get; } = source;
        public bool Ready { get; set; }
        public RoomParticipantDto ToDto() => new(Name, AlgorithmName, Ready);
    }

    private sealed class Room(string code, string hostId)
    {
        public string Code { get; } = code;
        public string HostId { get; } = hostId;
        public List<Player> Players { get; } = [];
        public GameEngine? Game { get; set; }
        public MatchResult? Result { get; set; }
        public bool ResultSaved { get; set; }
        public RoomStateDto ToDto() => new(Code, Game is not null, Game?.IsFinished ?? false,
            Game?.Tick ?? 0, Players.Select(p => p.ToDto()).ToArray());
    }
}
