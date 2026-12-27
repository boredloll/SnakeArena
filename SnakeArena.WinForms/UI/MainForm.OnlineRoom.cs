using SnakeArena.Network.Contracts;
using SnakeArena.WinForms.UI.Controls;

namespace SnakeArena.WinForms.UI;

public sealed partial class MainForm
{
    private (StyledButton Leave, StyledButton Retry) RoomButtons(OnlineSession s)
    {
        var leave = new StyledButton(s.Update.Room.Started ? "Отключиться" : "Выйти из комнаты");
        leave.Click += async (_, _) => await RoomAction(() => LeaveRoom(s));
        var retry = new StyledButton("Переподключиться", true);
        retry.Click += (_, _) =>
        {
            if (!s.Disconnected || _session != s) return;
            s.Disconnected = false;
            s.Reconnecting = "Восстанавливаем соединение…";
            _onlineError = null;
            _renderOnline?.Invoke();
            _ = WatchRoom(s);
        };
        return (leave, retry);
    }

    // Строим лобби и возвращаем действие для обновления его элементов при изменении комнаты.
    private Action OnlineLobby(Panel content, OnlineSession s)
    {
        var (container, players) = OnlineColumns(content);
        container.BackColor = Theme.Background;
        var card = new CardPanel { Dock = DockStyle.Fill };
        container.Controls.Add(card);
        card.Controls.Add(Label("Код комнаты", 10, FontStyle.Regular, Theme.Muted, 18, 22, 300));
        var code = Label(s.Code, 24, FontStyle.Bold, Theme.Text, 42, 22, 175);
        code.Name = "RoomCode";
        var copy = new StyledButton("Копировать") { Bounds = new Rectangle(216, 42, 166, 42) };
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(s.Code); copy.Text = "Скопировано"; }
            catch (System.Runtime.InteropServices.ExternalException) { copy.Text = "Повторить"; }
        };
        var status = Label("", 10, FontStyle.Regular, Theme.Muted, 98, 22, 360);
        status.Height = 54;
        var ready = new StyledButton("Готов") { Bounds = new Rectangle(22, 156, 174, 44) };
        var start = new StyledButton("Начать матч", true) { Bounds = new Rectangle(208, 156, 174, 44) };
        var (leave, retry) = RoomButtons(s);
        retry.Bounds = new Rectangle(22, 156, 360, 44);
        leave.Bounds = new Rectangle(22, 208, 360, 42);
        ready.Click += async (_, _) =>
        {
            if (s.Me is { } me) await RoomAction(() => ChangeRoom(s, s.Client.ReadyAsync(s.Code, s.Id, !me.Ready, expectedRules: s.Update.Room.Rules)));
        };
        start.Click += async (_, _) => await RoomAction(() => ChangeRoom(s, s.Client.StartAsync(s.Code, s.Id)));
        var source = InputFrame(OnlineEditor(_onlineDraft, true), 12);
        var summary = Label("", 10, FontStyle.Bold, Theme.Text, 268, 22, 360);
        summary.Name = "RoomSettings";
        var configure = new StyledButton("Настройки матча") { Bounds = new Rectangle(22, 303, 360, 42) };
        var algorithm = Label("Ваш алгоритм", 11, FontStyle.Bold, Theme.Text, 363, 22, 360);
        source.Visible = algorithm.Visible = !s.IsSpectator;
        void LayoutSource()
        {
            algorithm.Top = s.IsHost ? 363 : 310;
            source.SetBounds(22, algorithm.Top + 32, 360, Math.Max(1, card.Height - algorithm.Top - 54));
        }
        card.Resize += (_, _) => LayoutSource();
        configure.Click += (_, _) => EditRoomSettings(card, s);
        card.Controls.AddRange([code, copy, status, ready, start, retry, leave, summary, configure, algorithm, source]);

        var title = Label("", 14, FontStyle.Bold, Theme.Text, 0, 0, 360);
        title.Dock = DockStyle.Top;
        title.Height = 40;
        var rows = new Panel { Dock = DockStyle.Fill };
        players.Controls.AddRange([rows, title]);
        var slots = Enumerable.Range(0, 4).Select(i =>
        {
            var slot = new Panel { BackColor = Theme.SurfaceAlt };
            var name = Label("", 11, FontStyle.Bold, Theme.Text, 13, 16, 200);
            var state = Label("", 10, FontStyle.Bold, Theme.Accent, 13, 0, 90);
            state.TextAlign = ContentAlignment.MiddleRight;
            var details = Label("", 10, FontStyle.Regular, Theme.Muted, 44, 16, 200);
            slot.Controls.AddRange([name, state, details]);
            rows.Controls.Add(slot);
            void SizeSlot()
            {
                slot.SetBounds(0, 14 + i * 100, rows.Width, 86);
                state.Left = slot.Width - 106;
                name.Width = Math.Max(1, state.Left - 22);
                details.Width = Math.Max(1, slot.Width - 32);
            }
            rows.Resize += (_, _) => SizeSlot();
            SizeSlot();
            return (slot, name, state, details);
        }).ToArray();
        return () =>
        {
            var room = s.Update.Room;
            var rules = room.Rules ?? new MatchRules();
            string limit = rules.MaxTicks == 0 ? "Без лимита" : $"Лимит {rules.MaxTicks}";
            summary.Text = $"{rules.Width} × {rules.Height}    ·    {rules.TickMilliseconds} мс    ·    {limit}";
            configure.Visible = s.IsHost && room.Rules != null && !room.Started;
            configure.Enabled = !_busyOnline && s.Reconnecting == null;
            LayoutSource();
            var list = room.Participants;
            int count = list.Count(p => p.Ready);
            title.Text = $"Игроки {list.Count}/{rules.Capacity}    ·    готовы {count} из {list.Count}";
            for (int i = 0; i < slots.Length; ++i)
            {
                var (slot, name, state, details) = slots[i];
                slot.Visible = i < rules.Capacity;
                details.Visible = state.Visible = i < list.Count;
                if (i >= list.Count)
                {
                    name.Text = "Свободное место";
                    Looks.Style(name, null, Theme.Muted, 11);
                    state.Text = details.Text = "";
                    name.Top = (slot.Height - name.Height) / 2;
                    continue;
                }
                name.Top = 13;
                var p = list[i];
                name.Text = p.Name;
                Looks.Style(name, p.Look, p == s.Me ? Theme.Accent : Theme.Text, 11);
                state.Text = p.Ready ? "Готов" : "Ожидает";
                state.ForeColor = p.Ready ? Theme.Accent : Theme.Muted;
                string role = i == 0 ? "Ведущий" : "Игрок";
                details.Text = $"{role}{(p == s.Me ? " (вы)" : "")}   ·   {p.AlgorithmName}";
            }
            bool allReady = count == list.Count && count >= 2;
            ready.Visible = !s.IsSpectator && !s.Disconnected;
            start.Visible = s.IsHost && !s.Disconnected;
            ready.Width = s.IsHost ? 174 : 360;
            ready.Enabled = !_busyOnline && s.Reconnecting == null && !room.Started && s.Me != null;
            start.Enabled = ready.Enabled && allReady;
            ready.Text = s.Me?.Ready == true ? "Снять готовность" : "Готов";
            leave.Enabled = !_busyOnline;
            retry.Visible = s.Disconnected;
            status.ForeColor = s.Reconnecting != null || _onlineError != null ? Theme.Danger : Theme.Muted;
            status.Text = s.Reconnecting ?? _onlineError ?? (room.Started ? "Матч начинается…" :
                s.IsSpectator ? "Вы зритель. Поле откроется, когда ведущий начнёт матч." :
                list.Count < 2 ? "Передайте код другу. Для старта нужны двое." :
                s.Me?.Ready != true ? "Нажмите «Готов», чтобы подтвердить участие." :
                !allReady ? "Ждём готовности остальных игроков." :
                s.IsHost ? "Все готовы. Можно начинать матч." : "Все готовы. Матч запустит ведущий.");
        };
    }

    private void EditRoomSettings(Panel card, OnlineSession session)
    {
        if (!session.IsHost || session.Update.Room.Started || session.Update.Room.Rules is not { } rules) return;
        var panel = new CardPanel { Dock = DockStyle.Fill };
        card.Visible = false;
        card.Parent!.Controls.Add(panel);
        panel.Disposed += (_, _) =>
        {
            if (card.IsDisposed || card.Parent is not { Disposing: false }) return;
            card.Visible = true;
            _renderOnline?.Invoke();
        };
        var width = Input(panel, "Ширина поля", rules.Width, 16, 80, 68, 22, 174);
        var height = Input(panel, "Высота поля", rules.Height, 12, 60, 68, 208, 174);
        var speed = Input(panel, "Время хода, мс", rules.TickMilliseconds, 100, 1000, 152, 22, 174);
        speed.Increment = 20;
        var limit = Input(panel, "Лимит ходов", rules.MaxTicks == 0 ? 600 : rules.MaxTicks, 50, 10000, 236, 22, 174);
        limit.Increment = 50;
        var capacity = Input(panel, "Мест в комнате", rules.Capacity, 2, 4, 152, 208, 174);
        var unlimited = new CheckBox { Text = "Без лимита", Checked = rules.MaxTicks == 0,
            Bounds = new Rectangle(208, 264, 174, 32), ForeColor = Theme.Text, Font = Theme.Font(11) };
        limit.Enabled = !unlimited.Checked;
        unlimited.CheckedChanged += (_, _) => limit.Enabled = !unlimited.Checked;
        var note = Label("После изменения правил всем игрокам нужно снова нажать «Готов».",
            10, FontStyle.Regular, Theme.Muted, 322, 22, 360);
        note.Height = 66;
        var apply = new StyledButton("Применить", true) { Bounds = new Rectangle(22, 396, 174, 42) };
        var cancel = new StyledButton("Отмена") { Bounds = new Rectangle(208, 396, 174, 42) };
        cancel.Click += (_, _) => panel.Dispose();
        apply.Click += async (_, _) =>
        {
            if (_busyOnline || _session != session || !session.IsHost) return;
            var draft = new MatchRules((int)width.Value, (int)height.Value,
                unlimited.Checked ? 0 : (int)limit.Value, (int)speed.Value, (int)capacity.Value);
            panel.Enabled = false;
            await RoomAction(() => ChangeRoom(session, session.Client.ConfigureAsync(session.Code, session.Id, draft)));
            if (panel.IsDisposed) return;
            if (_onlineError == null) panel.Dispose();
            else { panel.Enabled = true; note.ForeColor = Theme.Danger; note.Text = _onlineError; }
        };
        panel.Controls.AddRange([Label("Настройки матча", 15, FontStyle.Bold, Theme.Text, 18, 22, 360),
            unlimited, note, apply, cancel]);
    }

    private Action OnlineInterrupted(Panel content, OnlineSession s)
    {
        var card = new CardPanel { Size = new Size(480, 246) };
        content.Controls.Add(card);
        void CenterCard() => card.Location = new Point((content.Width - card.Width) / 2,
            (content.Height - card.Height - content.Padding.Bottom) / 2);
        content.Resize += OnResize;
        void OnResize(object? sender, EventArgs args) => CenterCard();
        card.Disposed += (_, _) => content.Resize -= OnResize;
        CenterCard();
        var reason = Label(s.Update.Room.Interruption!, 11, FontStyle.Regular, Theme.Text, 96, 28, 424);
        reason.Height = 72;
        var again = new StyledButton("Ещё раунд", true) { Bounds = new Rectangle(28, 176, 206, 42) };
        var leave = new StyledButton("Выйти из комнаты") { Bounds = new Rectangle(246, 176, 206, 42) };
        again.Visible = !s.IsSpectator;
        if (s.IsSpectator) leave.SetBounds(28, 176, 424, 42);
        again.Click += async (_, _) => await RoomAction(() => EnterRoom(true, s));
        leave.Click += async (_, _) => await RoomAction(() => LeaveRoom(s));
        card.Controls.AddRange([Label($"Комната {s.Code}", 10, FontStyle.Regular, Theme.Muted, 22, 28, 424),
            Label("Матч прерван", 17, FontStyle.Bold, Theme.Gold, 48, 28, 424), reason, again, leave]);
        return () =>
        {
            reason.Text = _onlineError ?? s.Update.Room.Interruption!;
            leave.Enabled = again.Enabled = !_busyOnline;
        };
    }

    // Сетевой экран рисует снимки, полученные с сервера. Симуляция выполняется на сервере.
    private Action OnlineMatch(Panel content, OnlineSession s)
    {
        var bar = new Panel { Dock = DockStyle.Top, Height = 62 };
        var status = Label("", 11, FontStyle.Bold, Theme.Accent, 0, 0, 320);
        status.Height = 42;
        status.TextAlign = ContentAlignment.MiddleLeft;
        var (leave, retry) = RoomButtons(s);
        var again = new StyledButton("Ещё раунд", true);
        again.Click += async (_, _) => await RoomAction(() => EnterRoom(true, s));
        bar.Controls.AddRange([status, again, leave, retry]);
        bar.Resize += (_, _) =>
        {
            leave.SetBounds(bar.Width - 158, 0, 158, 42);
            again.Bounds = retry.Bounds = new Rectangle(leave.Left - 192, 0, 180, 42);
            status.Width = Math.Max(1, (s.IsSpectator && !s.Disconnected ? leave.Left : again.Left) - 12);
        };
        var board = new ArenaBoard();
        var field = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(8) };
        field.Controls.AddRange([board, new BoardLegend()]);
        var roster = CreateRoster();
        roster.Dock = DockStyle.Right;
        roster.Width = 270;
        content.Controls.AddRange([field, new Panel { Dock = DockStyle.Right, Width = 14 }, roster, bar]);
        return () =>
        {
            var update = s.Update;
            var warning = s.Reconnecting ?? _onlineError ?? update.StorageWarning;
            var limit = update.Room.Rules?.MaxTicks ?? 600;
            var state = update.Result != null ? "матч завершён" :
                limit == 0 ? $"ход {update.Room.Tick} · без лимита" : $"ход {update.Room.Tick} из {limit}";
            string role = s.IsSpectator ? "Зритель · " : "";
            status.Text = warning ?? $"{role}Комната {s.Code}    ·    {state}";
            status.ForeColor = warning != null ? Theme.Gold : Theme.Accent;
            again.Visible = !s.IsSpectator && update.Result != null;
            retry.Visible = s.Disconnected;
            leave.Enabled = again.Enabled = !_busyOnline;
            if (update.Snapshot is { } snapshot)
            {
                board.Show(snapshot);
                RenderPlayers(snapshot);
            }
            if (update.Result is { } result)
                board.Finish(result, () => Navigate("Результаты", result));
        };
    }
}
