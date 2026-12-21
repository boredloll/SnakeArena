using SnakeArena.Network.Client;
using SnakeArena.Network.Contracts;
using SnakeArena.WinForms.UI.Controls;

namespace SnakeArena.WinForms.UI;

public sealed partial class MainForm
{
    // Соединение живёт дольше страницы. При смене раздела обновляется только модель комнаты.
    private sealed class OnlineSession(ArenaClient client, RoomJoinedDto joined, string name) : IDisposable
    {
        public ArenaClient Client { get; } = client;
        public string Id { get; } = joined.ParticipantId;
        public string Code { get; } = joined.Room.Code;
        public CancellationTokenSource Watch { get; } = new();
        public RoomUpdate Update { get; set; } = new(joined.Room, null, null);
        public RoomParticipantDto? Me => Update.Room.Participants.FirstOrDefault(p => p.Name == name);
        public bool IsHost => Update.Room.Participants.FirstOrDefault()?.Name == name;
        public bool Disconnected { get; set; }

        public void Dispose()
        {
            Watch.Cancel();
            Watch.Dispose();
            Client.Dispose();
        }
    }

    private OnlineSession? _session;
    private Action? _renderOnline;
    private string _onlineAddress = "http://127.0.0.1:5055";
    private string _onlineName = "Участник";
    private string _onlineDraft = "вперед(4)\nвправо";
    private string? _onlineKey;
    private string _joinCode = "";
    private bool _busyOnline;
    private string? _onlineError;
    private bool _leavingOnClose;

    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel || e.CloseReason != CloseReason.UserClosing) return;
        if (_leavingOnClose) { e.Cancel = true; return; }
        if (_session is not { Update.Room.Started: false } s) return;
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

    private async Task WatchRoom(OnlineSession session)
    {
        var token = session.Watch.Token;
        try
        {
            await session.Client.WatchAsync(session.Code, update =>
            {
                if (token.IsCancellationRequested || IsDisposed) return;
                session.Update = update;
                if (update.Result is { } result)
                {
                    _currentResult = result;
                    try { _results.Save(result); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        _onlineError = "Не удалось записать локальный результат.";
                    }
                }
                _renderOnline?.Invoke();
            }, token);
            if (!token.IsCancellationRequested && session.Update.Result == null)
                throw new IOException("Сервер закрыл соединение.");
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            session.Disconnected = true;
            _onlineError = "Соединение прервано. " + ex.Message;
            _renderOnline?.Invoke();
        }
        catch (Exception) when (token.IsCancellationRequested) { }
    }

    private async Task RoomAction(Func<Task> action)
    {
        if (_busyOnline) return;
        _busyOnline = true;
        _onlineError = null;
        _renderOnline?.Invoke();
        try { await action(); }
        catch (Exception ex) { _onlineError = ex.Message; }
        finally
        {
            _busyOnline = false;
            _renderOnline?.Invoke();
        }
    }

    private async Task EnterRoom(bool create)
    {
        if (!create && (_joinCode.Length != 6 || !_joinCode.All(char.IsAsciiDigit)))
            throw new ArgumentException("Введите шестизначный код комнаты.");
        if (_scriptParser.Parse(_onlineDraft).Diagnostics.FirstOrDefault() is { } error)
            throw new ArgumentException(error.ToString());
        string algorithm = _onlineKey is null ? "Мой алгоритм" : BuiltIn(_onlineKey)?.Name ?? _onlineKey[7..];
        var client = new ArenaClient(_onlineAddress.Trim());
        try
        {
            var joined = create
                ? await client.CreateAsync(_onlineName, _onlineDraft, algorithm: algorithm)
                : await client.JoinAsync(_joinCode, _onlineName, _onlineDraft, algorithm: algorithm);
            if (IsDisposed) { client.Dispose(); return; }
            _joinCode = joined.Room.Code;
            _session = new OnlineSession(client, joined, _onlineName.Trim());
            _ = WatchRoom(_session);
        }
        catch { client.Dispose(); throw; }
    }

    private Control BuildOnlineGame()
    {
        if (_session is null) _onlineError = null;
        var page = Page("Сетевая игра");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            Margin = Padding.Empty, Padding = new Padding(28, 0, 28, 24), BackColor = Theme.Background };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 416));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ((TableLayoutPanel)page.Tag!).Controls.Add(layout, 0, 1);
        var card = new CardPanel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0, 0, 12, 0), Padding = Padding.Empty };
        layout.Controls.Add(card, 0, 0);
        TextBox Field(string caption, string initial, int x, int y, int width)
        {
            card.Controls.Add(Label(caption, 9, FontStyle.Bold, Theme.Muted, y, x, width));
            var field = new TextBox { Text = initial, BorderStyle = BorderStyle.None,
                BackColor = Theme.SurfaceAlt, ForeColor = Theme.Text, Font = Theme.Font(10) };
            var frame = InputFrame(field, 10);
            frame.Bounds = new Rectangle(x, y + 24, width, 36);
            card.Controls.Add(frame);
            return field;
        }
        var address = Field("Адрес сервера", _onlineAddress, 20, 14, 364);
        var name = Field("Имя участника", _onlineName, 20, 86, 204);
        var code = Field("Код комнаты", _joinCode, 236, 86, 148);
        name.MaxLength = 32;
        code.MaxLength = 6;
        code.PlaceholderText = "6 цифр";
        address.TextChanged += (_, _) => _onlineAddress = address.Text;
        name.TextChanged += (_, _) => _onlineName = name.Text;
        code.TextChanged += (_, _) => _joinCode = code.Text.Trim();
        card.Controls.Add(Label("Алгоритм", 9, FontStyle.Bold, Theme.Muted, 157, 20, 364));
        var choices = new ArenaCombo { Bounds = new Rectangle(20, 181, 364, 36),
            DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Theme.SurfaceAlt, ForeColor = Theme.Text };
        StyleDropDown(choices);
        choices.Items.Add("Свой код");
        choices.Items.AddRange(AvailableAlgorithms().Cast<object>().ToArray());
        choices.SelectedItem = choices.Items.OfType<AlgorithmChoice>().FirstOrDefault(c => c.Key == _onlineKey);
        if (choices.SelectedIndex < 0) { choices.SelectedIndex = 0; _onlineKey = null; }
        var script = new ScriptEditor { Text = _onlineDraft, BackColor = Theme.Background,
            ForeColor = Theme.Text, Font = new Font("Cascadia Mono", 10) };
        var frame = InputFrame(script, 10);
        frame.Bounds = new Rectangle(20, 227, 364, 116);
        card.Controls.Add(choices);
        bool loading = false;
        choices.SelectedIndexChanged += (_, _) => SafeAction(() =>
        {
            _onlineKey = null;
            if (choices.SelectedItem is not AlgorithmChoice selected) return;
            loading = true;
            try { script.Text = SourceFor(selected.Key); _onlineKey = selected.Key; }
            finally { loading = false; }
        });
        script.TextChanged += (_, _) =>
        {
            _onlineDraft = script.Text;
            if (!loading) choices.SelectedIndex = 0;
        };

        StyledButton ActionButton(string caption, int x, int y, bool primary = false)
        {
            var button = new StyledButton(caption, primary) { Bounds = new Rectangle(x, y, 176, 42) };
            card.Controls.Add(button);
            return button;
        }
        var create = ActionButton("Создать", 20, 358, true);
        var join = ActionButton("Войти", 208, 358);
        var ready = ActionButton("Готов", 20, 412);
        var start = ActionButton("Начать матч", 208, 412, true);
        var leave = ActionButton("Выйти из комнаты", 20, 358);
        var retry = ActionButton("Переподключиться", 208, 358);
        var boardCard = new CardPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(16) };
        var status = Label("", 10, FontStyle.Bold, Theme.Accent, 0, 0, 340);
        status.Height = 48;
        status.Dock = DockStyle.Top;
        var players = Label("", 10, FontStyle.Regular, Theme.Text, 0, 0, 340);
        players.Height = 100;
        players.Dock = DockStyle.Top;
        var board = new ArenaBoard();
        var codeLabel = Label("Код алгоритма", 12, FontStyle.Bold, Theme.Text, 0, 0, 240);
        codeLabel.Dock = DockStyle.Top;
        codeLabel.Height = 40;
        boardCard.Controls.AddRange([board, frame, codeLabel, players, status]);
        layout.Controls.Add(boardCard, 1, 0);

        create.Click += async (_, _) => await RoomAction(() => EnterRoom(true));
        join.Click += async (_, _) => await RoomAction(() => EnterRoom(false));
        ready.Click += async (_, _) =>
        {
            if (_session is { Me: { } me } s)
                await RoomAction(() => s.Client.ReadyAsync(s.Code, s.Id, !me.Ready));
        };
        start.Click += async (_, _) =>
        {
            if (_session is { } s) await RoomAction(() => s.Client.StartAsync(s.Code, s.Id));
        };
        leave.Click += async (_, _) => await RoomAction(async () =>
        {
            if (_session is not { } s) return;
            if (!s.Update.Room.Started && !s.Disconnected) await s.Client.LeaveAsync(s.Code, s.Id);
            s.Dispose();
            _session = null;
            _joinCode = "";
        });
        retry.Click += (_, _) =>
        {
            if (_session is not { Disconnected: true } s) return;
            s.Disconnected = false;
            _onlineError = null;
            Render();
            _ = WatchRoom(s);
        };

        void Render()
        {
            var s = _session;
            var room = s?.Update.Room;
            bool editing = s == null && !_busyOnline;
            bool playing = room?.Started == true;
            board.Visible = playing;
            codeLabel.Visible = !playing;
            var target = playing ? card : boardCard;
            if (frame.Parent != target || frame.Dock != (playing ? DockStyle.None : DockStyle.Fill))
            {
                frame.Dock = playing ? DockStyle.None : DockStyle.Fill;
                target.Controls.Add(frame);
                if (playing) frame.Bounds = new Rectangle(20, 227, 364, 116);
                frame.BringToFront();
            }
            create.Top = join.Top = 242;
            leave.Top = retry.Top = playing ? 358 : 242;
            ready.Top = start.Top = 296;
            bool lobby = room is { Started: false } && !_busyOnline && s?.Disconnected == false;
            address.ReadOnly = name.ReadOnly = code.ReadOnly = script.ReadOnly = !editing;
            choices.Enabled = create.Enabled = join.Enabled = editing;
            create.Visible = join.Visible = s == null;
            leave.Visible = s != null;
            leave.Enabled = !_busyOnline;
            leave.Width = s?.Disconnected == true ? 176 : 364;
            leave.Text = room?.Started == true || s?.Disconnected == true ? "Отключиться" : "Выйти из комнаты";
            retry.Visible = s?.Disconnected == true;
            bool showReady = room is { Started: false } && s?.Disconnected == false;
            bool showStart = showReady && s?.IsHost == true;
            ready.Visible = showReady;
            start.Visible = showStart;
            ready.Width = showStart ? 176 : 364;
            ready.Enabled = lobby && s?.Me != null;
            ready.Text = s?.Me?.Ready == true ? "Снять готовность" : "Готов";
            start.Enabled = lobby && s?.IsHost == true && room!.Participants.Count >= 2 && room.Participants.All(p => p.Ready);
            players.Visible = room is { Started: false };
            status.ForeColor = _onlineError == null ? Theme.Accent : Theme.Danger;
            status.Visible = room != null || _onlineError != null || _busyOnline;
            if (_onlineError != null || _busyOnline) status.Text = _onlineError ?? "Подключение…";
            if (s == null || room == null)
            {
                code.Text = _joinCode;
                board.ResetPreview();
                return;
            }
            code.Text = s.Code;
            if (_onlineError == null && !_busyOnline)
            {
                string state = room.Finished ? "матч завершён" : room.Started ? $"тик {room.Tick}" :
                    $"готовы {room.Participants.Count(p => p.Ready)} из {room.Participants.Count}";
                status.Text = $"Комната {room.Code}  ·  {state}  {s.Update.StorageWarning}";
                if (s.Update.StorageWarning != null) status.ForeColor = Theme.Gold;
            }
            if (!room.Started)
            {
                board.ResetPreview();
                players.Text = string.Join(Environment.NewLine, room.Participants.Select((p, i) =>
                    $"{(i == 0 ? "Ведущий" : "Игрок")}  ·  {(p.Ready ? "готов" : "ожидает")}  ·  {p.Name}"));
            }
            if (s.Update.Snapshot is { } snapshot) board.Show(snapshot);
            if (s.Update.Result is { } result)
                board.Finish(result, () => Navigate("Результаты", result));
        }
        _renderOnline = Render;
        page.Disposed += (_, _) => _renderOnline = null;
        Render();
        return page;
    }
}
