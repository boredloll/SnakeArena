using SnakeArena.Core.Game;
using SnakeArena.Core.Statistics;

namespace SnakeArena.Network.Contracts;

public sealed record CreateRoomRequest(string HostName, string AlgorithmName, string ScriptSource, bool TrackPresence = false);
public sealed record JoinRoomRequest(string RoomCode, string ParticipantName, string AlgorithmName, string ScriptSource, bool TrackPresence = false);
public sealed record RoomParticipantDto(string Name, string AlgorithmName, bool Ready);
public sealed record RoomStateDto(string Code, bool Started, bool Finished, int Tick, IReadOnlyList<RoomParticipantDto> Participants,
    long Revision = 0);
public sealed record RoomJoinedDto(string ParticipantId, RoomStateDto Room);
public sealed record ReadyRequest(string ParticipantId, bool Ready);
public sealed record StartRoomRequest(string ParticipantId);
public sealed record LeaveRoomRequest(string ParticipantId);
public sealed record RematchRequest(string ParticipantId);
public sealed record GameSnapshotMessage(GameSnapshot Snapshot);
public sealed record RoomUpdate(RoomStateDto Room, GameSnapshot? Snapshot, MatchResult? Result,
    string? StorageWarning = null);
