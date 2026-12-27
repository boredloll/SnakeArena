using SnakeArena.Network.Client;
using SnakeArena.Network.Contracts;

namespace SnakeArena.WinForms.UI;

public sealed partial class MainForm
{
    // Соединение живёт дольше страницы. При смене раздела обновляется только модель комнаты.
    private sealed class OnlineSession(ArenaClient client, RoomStateDto room, string? participantId, string? name) : IDisposable
    {
        public ArenaClient Client { get; } = client;
        public string? ParticipantId { get; } = participantId;
        public bool IsSpectator => ParticipantId == null;
        public string Id => ParticipantId ?? throw new InvalidOperationException("Действие доступно только игроку.");
        public string Code { get; } = room.Code;
        public CancellationTokenSource Watch { get; } = new();
        public RoomUpdate Update { get; set; } = new(room, null, null);
        public RoomParticipantDto? Me => Update.Room.Participants.FirstOrDefault(p => p.Name == name);
        public bool IsHost => !IsSpectator && Update.Room.Participants.FirstOrDefault()?.Name == name;
        public string? Reconnecting { get; set; }
        public bool Disconnected { get; set; }

        public void Dispose()
        {
            if (Watch.IsCancellationRequested) return;
            Watch.Cancel();
            Watch.Dispose();
            Client.Dispose();
        }
    }

    private OnlineSession? _session;
    private Action? _renderOnline;
    internal const string LocalServer = "http://127.0.0.1:5055";
    private readonly string _defaultServer;
    private bool _useLocalServer;
    private string? _customServer;
    internal string OnlineAddress => _customServer?.Trim() ?? (_useLocalServer ? LocalServer : _defaultServer);

    // Считываем адрес интернет-сервера из server.txt рядом с приложением.
    internal static string ReadServer(string directory)
    {
        try
        {
            var file = new FileInfo(Path.Combine(directory, "server.txt"));
            if (!file.Exists || file.Length > 2048) return LocalServer;
            string value = File.ReadAllText(file.FullName).Trim();
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri)
                && uri.Scheme == "https" && uri.Host.Length > 0
                && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0)
                return value.TrimEnd('/');
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning("Настройки сервера: {0}", ex.Message);
        }
        return LocalServer;
    }
    private string _onlineName = $"Игрок {Random.Shared.Next(1000, 10000)}";
    private string _onlineDraft = "";
    private string _customSource = "вперед(4)\nвправо";
    private string? _onlineKey = CarefulChoice;
    private string _joinCode = "";
    private bool _busyOnline;
    private string? _onlineError;
    private bool _leavingOnClose;

    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel || e.CloseReason != CloseReason.UserClosing) return;
        if (_leavingOnClose) { e.Cancel = true; return; }
        if (_session is not { IsSpectator: false, Update.Room.Finished: false } s) return;
        e.Cancel = true;
        _leavingOnClose = true;
        Enabled = false;
        await Task.Yield();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try { await s.Client.LeaveAsync(s.Code, s.Id, limit.Token); }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Выход при закрытии: {0}", ex.Message); }
        finally
        {
            if (_session == s) { _session = null; s.Dispose(); }
            _leavingOnClose = false;
            if (!IsDisposed) Close();
        }
    }

    internal void OpenOnline(int player)
    {
        _useLocalServer = true;
        _customServer = null;
        _onlineName = $"Игрок {player}";
        _onlineKey = player == 1 ? "built:north" : "built:south";
        Text = "Snake Arena — " + _onlineName;
        Navigate("Сетевая игра");
    }

    // Принимаем обновления комнаты и пытаемся восстановить связь после временного обрыва.
    private async Task WatchRoom(OnlineSession session)
    {
        var token = session.Watch.Token;
        int failures = 0;
        while (!token.IsCancellationRequested)
        {
            long connectedAt = Environment.TickCount64;
            try
            {
                await session.Client.WatchAsync(session.Code, update =>
                {
                    // Запоздалый кадр не должен перезаписать более свежее состояние, полученное через HTTP.
                    if (token.IsCancellationRequested || IsDisposed || update.Room.Revision < session.Update.Room.Revision) return;
                    session.Reconnecting = null;
                    session.Update = update;
                    if (!session.IsSpectator && update.Result is { } result)
                    {
                        _currentResult = result;
                        try { _results.Save(result); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        { _onlineError = "Не удалось записать локальный результат."; }
                    }
                    _renderOnline?.Invoke();
                }, token, session.ParticipantId);
                if (token.IsCancellationRequested || session.Update.Result != null || session.Update.Room.Interruption != null) return;
            }
            catch (Exception) when (token.IsCancellationRequested) { return; }
            catch (Exception ex) when (ex is IOException or System.Net.WebSockets.WebSocketException
                or OperationCanceledException or HttpRequestException or System.Text.Json.JsonException)
            { System.Diagnostics.Trace.TraceWarning("Связь с комнатой: {0}", ex.Message); }
            if (token.IsCancellationRequested || session.Update.Room.Interruption != null || session.Update.Result != null) return;
            if (Environment.TickCount64 - connectedAt >= 10000) failures = 0;
            if (++failures > 3)
            {
                session.Disconnected = true;
                session.Reconnecting = "Связь потеряна. Переподключитесь или выйдите.";
                _renderOnline?.Invoke();
                return;
            }
            session.Reconnecting = $"Восстанавливаем соединение…  {failures} из 3";
            _renderOnline?.Invoke();
            try { await Task.Delay(TimeSpan.FromMilliseconds(500 * failures * failures), token); }
            catch (OperationCanceledException) { return; }
        }
    }

    private static string ConnectionError(Exception ex) => ex switch
    {
        HttpRequestException => "Нет связи с сервером. Для локальной игры запустите Start-Server.cmd и выберите «Этот ПК».",
        OperationCanceledException => "Сервер не ответил вовремя. Повторите попытку.",
        System.Text.Json.JsonException or InvalidDataException => "Проверьте адрес и версию сервера Snake Arena.",
        _ => ex.Message
    };

    // Флаг занятости защищает от повторного запуска действий кнопками, пока ждём ответа сервера.
    private async Task RoomAction(Func<Task> action)
    {
        if (_busyOnline || _leavingOnClose) return;
        _busyOnline = true;
        _onlineError = null;
        _renderOnline?.Invoke();
        try { await action(); }
        catch (Exception ex) { _onlineError = ConnectionError(ex); }
        finally
        {
            _busyOnline = false;
            _renderOnline?.Invoke();
        }
    }

    private void ValidateRoomCode()
    {
        if (_joinCode.Length != 6 || !_joinCode.All(char.IsAsciiDigit))
            throw new ArgumentException("Введите шестизначный код комнаты.");
    }

    private async Task SpectateRoom()
    {
        ValidateRoomCode();
        var client = new ArenaClient(OnlineAddress);
        try
        {
            // Зритель только читает комнату и подписывается на кадры без регистрации игрока.
            var room = await client.GetRoomAsync(_joinCode);
            if (room.Finished) throw new InvalidOperationException("Матч уже завершён.");
            if (IsDisposed || Disposing) { client.Dispose(); return; }
            _session = new OnlineSession(client, room, null, null);
            _ = WatchRoom(_session);
        }
        catch { client.Dispose(); throw; }
    }

    private async Task EnterRoom(bool create, OnlineSession? previous = null)
    {
        if (!create) ValidateRoomCode();
        if (string.IsNullOrWhiteSpace(_onlineName)) throw new ArgumentException("Укажите имя игрока.");
        if (_scriptParser.Parse(_onlineDraft).Diagnostics.FirstOrDefault() is { } error)
            throw new ArgumentException(error.ToString());
        string algorithm = _onlineKey is null ? "Мой алгоритм" : BuiltIn(_onlineKey)?.Name ?? _onlineKey[7..];
        var client = new ArenaClient(OnlineAddress, trackPresence: true);
        try
        {
            var joined = previous != null ? await client.RematchAsync(previous.Code, previous.Id)
                : create ? await client.CreateAsync(_onlineName, _onlineDraft, algorithm: algorithm, look: _appearance.Looks[4])
                : await client.JoinAsync(_joinCode, _onlineName, _onlineDraft, algorithm: algorithm, look: _appearance.Looks[4]);
            if (IsDisposed || Disposing)
            {
                try { await client.LeaveAsync(joined.Room.Code, joined.ParticipantId); }
                finally { client.Dispose(); }
                return;
            }
            previous?.Dispose();
            _joinCode = joined.Room.Code;
            _session = new OnlineSession(client, joined.Room, joined.ParticipantId, _onlineName.Trim());
            _ = WatchRoom(_session);
        }
        catch { client.Dispose(); throw; }
    }

    private async Task ChangeRoom(OnlineSession session, Task<RoomStateDto> change)
    {
        var room = await change;
        if (_session == session && room.Revision > session.Update.Room.Revision)
            session.Update = session.Update with { Room = room };
    }

    private async Task LeaveRoom(OnlineSession session)
    {
        try
        {
            if (!session.IsSpectator && !session.Update.Room.Finished)
            {
                using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try { await session.Client.LeaveAsync(session.Code, session.Id, limit.Token); }
                catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
                { System.Diagnostics.Trace.TraceWarning("Связь при выходе: {0}", ex.Message); }
            }
        }
        finally
        {
            session.Dispose();
            _session = null;
            _joinCode = "";
        }
    }
}
