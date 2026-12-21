using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using SnakeArena.Network.Contracts;
using SnakeArena.Core.Statistics;

namespace SnakeArena.Network.Client;

public sealed class ArenaClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly Uri _baseUri;
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public ArenaClient(string address)
    {
        _baseUri = new Uri(address.TrimEnd('/') + "/", UriKind.Absolute);
        if (_baseUri.Scheme is not ("http" or "https")) throw new ArgumentException("Адрес должен начинаться с http:// или https://.");
        _http = new HttpClient { BaseAddress = _baseUri, Timeout = TimeSpan.FromSeconds(10) };
    }

    public Task<RoomJoinedDto> CreateAsync(string name, string script, CancellationToken ct = default, string algorithm = "Мой алгоритм") =>
        PostAsync<RoomJoinedDto>("rooms", new CreateRoomRequest(name, algorithm, script), ct);

    public Task<RoomJoinedDto> JoinAsync(string code, string name, string script, CancellationToken ct = default, string algorithm = "Мой алгоритм") =>
        PostAsync<RoomJoinedDto>($"rooms/{Uri.EscapeDataString(code)}/join",
            new JoinRoomRequest(code, name, algorithm, script), ct);

    public Task<RoomStateDto> LeaveAsync(string code, string id, CancellationToken ct = default) =>
        PostAsync<RoomStateDto>($"rooms/{Uri.EscapeDataString(code)}/leave", new LeaveRoomRequest(id), ct);

    public Task<RoomStateDto> ReadyAsync(string code, string id, bool ready, CancellationToken ct = default) =>
        PostAsync<RoomStateDto>($"rooms/{Uri.EscapeDataString(code)}/ready", new ReadyRequest(id, ready), ct);

    public Task<RoomStateDto> StartAsync(string code, string id, CancellationToken ct = default) =>
        PostAsync<RoomStateDto>($"rooms/{Uri.EscapeDataString(code)}/start", new StartRoomRequest(id), ct);

    public async Task<IReadOnlyList<MatchResult>> ListResultsAsync(CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<MatchResult[]>("results", Options, ct) ?? [];

    public async Task WatchAsync(string code, Action<RoomUpdate> onUpdate, CancellationToken ct)
    {
        using var socket = new ClientWebSocket();
        var uri = new UriBuilder(_baseUri)
        {
            Scheme = _baseUri.Scheme == "https" ? "wss" : "ws",
            Path = new Uri(_baseUri, $"rooms/{Uri.EscapeDataString(code)}/stream").AbsolutePath
        }.Uri;
        await socket.ConnectAsync(uri, ct);
        var buffer = new byte[8192];
        while (!ct.IsCancellationRequested && socket.State == WebSocketState.Open)
        {
            using var message = new MemoryStream();
            WebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(buffer, ct);
                if (part.MessageType == WebSocketMessageType.Close) return;
                message.Write(buffer, 0, part.Count);
                if (message.Length > 1_000_000) throw new InvalidDataException("Сетевое сообщение слишком велико.");
            } while (!part.EndOfMessage);
            var update = JsonSerializer.Deserialize<RoomUpdate>(Encoding.UTF8.GetString(message.ToArray()), Options);
            if (update is not null) onUpdate(update);
        }
    }

    private async Task<T> PostAsync<T>(string path, object request, CancellationToken ct)
    {
        using var response = await _http.PostAsJsonAsync(path, request, Options, ct);
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadFromJsonAsync<ErrorResponse>(Options, ct);
            throw new InvalidOperationException(error?.Error ?? $"Ошибка сервера: {(int)response.StatusCode}.");
        }
        return await response.Content.ReadFromJsonAsync<T>(Options, ct)
            ?? throw new InvalidDataException("Сервер вернул пустой ответ.");
    }

    public void Dispose() => _http.Dispose();
    private sealed record ErrorResponse(string Error);
}
