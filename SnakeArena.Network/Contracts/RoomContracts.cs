using SnakeArena.Core.Game;
using SnakeArena.Core.Statistics;

namespace SnakeArena.Network.Contracts;

// Сетевые контракты задают поля запросов и ответов для клиента и сервера.
public sealed record CreateRoomRequest(string HostName, string AlgorithmName, string ScriptSource, bool TrackPresence = false, SnakeLook? Look = null);
public sealed record JoinRoomRequest(string RoomCode, string ParticipantName, string AlgorithmName, string ScriptSource, bool TrackPresence = false, SnakeLook? Look = null);
public sealed record RoomParticipantDto(string Name, string AlgorithmName, bool Ready, SnakeLook? Look = null);
public sealed record MatchRules(int Width = 30, int Height = 22, int MaxTicks = 600, int TickMilliseconds = 160,
    int Capacity = 4);
public sealed record ConfigureRoomRequest(string ParticipantId, MatchRules Rules);
public sealed record RoomStateDto(string Code, bool Started, bool Finished, int Tick, IReadOnlyList<RoomParticipantDto> Participants,
    long Revision = 0, string? Interruption = null, MatchRules? Rules = null);
public sealed record RoomJoinedDto(string ParticipantId, RoomStateDto Room);
public sealed record ReadyRequest(string ParticipantId, bool Ready, MatchRules? ExpectedRules = null);
public sealed record StartRoomRequest(string ParticipantId);
public sealed record LeaveRoomRequest(string ParticipantId);
public sealed record RematchRequest(string ParticipantId);
public sealed record GameSnapshotMessage(GameSnapshot Snapshot);
// Одно обновление объединяет состояние комнаты, снимок поля и доступный итог матча.
public sealed record RoomUpdate(RoomStateDto Room, GameSnapshot? Snapshot, MatchResult? Result,
    string? StorageWarning = null);
