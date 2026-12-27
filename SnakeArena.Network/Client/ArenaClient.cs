using SnakeArena.Core.Game;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using SnakeArena.Network.Contracts;
using SnakeArena.Core.Statistics;

namespace SnakeArena.Network.Client;

// Действия игрока отправляются по HTTP. Состояние комнаты и поля приходит через WebSocket.
public sealed class ArenaClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly Uri _baseUri;
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    private readonly bool _trackPresence;

    public ArenaClient(string address, bool trackPresence = false)
    {
        _trackPresence = trackPresence;
        if (!Uri.TryCreate(address.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https") || uri.Host.Length == 0
            || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.UserInfo.Length != 0)
            throw new ArgumentException("Введите адрес сервера, например http://127.0.0.1:5055.");
        _baseUri = uri;
        _http = new HttpClient { BaseAddress = _baseUri, Timeout = TimeSpan.FromSeconds(7) };
    }

    public Task<RoomJoinedDto> CreateAsync(string name, string script, CancellationToken ct = default, string algorithm = "Мой алгоритм", SnakeLook? look = null) =>
        PostAsync<RoomJoinedDto>("rooms", new CreateRoomRequest(name, algorithm, script, _trackPresence, look), ct);

    public Task<RoomJoinedDto> JoinAsync(string code, string name, string script, CancellationToken ct = default, string algorithm = "Мой алгоритм", SnakeLook? look = null) =>
        PostAsync<RoomJoinedDto>($"rooms/{Uri.EscapeDataString(code)}/join",
            new JoinRoomRequest(code, name, algorithm, script, _trackPresence, look), ct);

    public Task<RoomJoinedDto> RematchAsync(string code, string id, CancellationToken ct = default) =>
        PostAsync<RoomJoinedDto>($"rooms/{Uri.EscapeDataString(code)}/rematch", new RematchRequest(id), ct);

    public Task<RoomStateDto> LeaveAsync(string code, string id, CancellationToken ct = default) =>
        PostAsync<RoomStateDto>($"rooms/{Uri.EscapeDataString(code)}/leave", new LeaveRoomRequest(id), ct);

    public Task<RoomStateDto> ReadyAsync(string code, string id, bool ready, CancellationToken ct = default, MatchRules? expectedRules = null) =>
        PostAsync<RoomStateDto>($"rooms/{Uri.EscapeDataString(code)}/ready", new ReadyRequest(id, ready, expectedRules), ct);

    public Task<RoomStateDto> ConfigureAsync(string code, string id, MatchRules rules, CancellationToken ct = default) =>
        PostAsync<RoomStateDto>($"rooms/{Uri.EscapeDataString(code)}/settings", new ConfigureRoomRequest(id, rules), ct);

    public Task<RoomStateDto> StartAsync(string code, string id, CancellationToken ct = default) =>
        PostAsync<RoomStateDto>($"rooms/{Uri.EscapeDataString(code)}/start", new StartRoomRequest(id), ct);

    public async Task<IReadOnlyList<MatchResult>> ListResultsAsync(CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<MatchResult[]>("results", Options, ct) ?? [];

    public async Task<RoomStateDto> GetRoomAsync(string code, CancellationToken ct = default)
    {
        using var response = await _http.GetAsync($"rooms/{Uri.EscapeDataString(code)}", ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            throw new InvalidOperationException("Комната не найдена. Проверьте код и сервер.");
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<RoomStateDto>(Options, ct)
            ?? throw new InvalidDataException("Сервер вернул пустой ответ.");
    }

    public async Task WatchAsync(string code, Action<RoomUpdate> onUpdate, CancellationToken ct, string? participantId = null)
    {
        using var socket = new ClientWebSocket();
        socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(5);
        socket.Options.KeepAliveTimeout = TimeSpan.FromSeconds(5);
        if (participantId != null) socket.Options.SetRequestHeader("X-Arena-Player", participantId);
        var uri = new UriBuilder(_baseUri)
        {
            Scheme = _baseUri.Scheme == "https" ? "wss" : "ws",
            Path = new Uri(_baseUri, $"rooms/{Uri.EscapeDataString(code)}/stream").AbsolutePath
        }.Uri;
        // Ограничение времени применяется к открытию соединения. После подключения поток работает до отмены или конца матча.
        using (var handshake = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            handshake.CancelAfter(TimeSpan.FromSeconds(6));
            await socket.ConnectAsync(uri, handshake.Token);
        }
        var buffer = new byte[8192];
        while (!ct.IsCancellationRequested && socket.State == WebSocketState.Open)
        {
            // Собираем все фрагменты сообщения в один JSON, ограничивая его размер.
            using var message = new MemoryStream();
            WebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(buffer, ct);
                if (part.MessageType == WebSocketMessageType.Close) return;
                message.Write(buffer, 0, part.Count);
                if (message.Length > 1_000_000) throw new InvalidDataException("Сетевое сообщение слишком велико.");
            } while (!part.EndOfMessage);
            var update = JsonSerializer.Deserialize<RoomUpdate>(message.GetBuffer().AsSpan(0, (int)message.Length), Options);
            if (update is not null)
            {
                onUpdate(update);
                if (update.Result != null || update.Room.Interruption != null)
                {
                    using var finish = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    try { await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, finish.Token); }
                    catch (Exception ex) when (ex is WebSocketException or OperationCanceledException) { }
                    return;
                }
            }
        }
    }

    private async Task<T> PostAsync<T>(string path, object request, CancellationToken ct)
    {
        using var response = await _http.PostAsJsonAsync(path, request, Options, ct);
        // При отказе сервера передаём его сообщение об ошибке в интерфейс.
        if (!response.IsSuccessStatusCode)
        {
            ErrorResponse? error = null;
            try { error = await response.Content.ReadFromJsonAsync<ErrorResponse>(Options, ct); }
            catch (JsonException) { }
            throw new InvalidOperationException(error?.Error ?? $"Нет ответа от арены (HTTP {(int)response.StatusCode}). Проверьте адрес.");
        }
        return await response.Content.ReadFromJsonAsync<T>(Options, ct)
            ?? throw new InvalidDataException("Сервер вернул пустой ответ.");
    }

    public void Dispose() => _http.Dispose();
    private sealed record ErrorResponse(string Error);
}
