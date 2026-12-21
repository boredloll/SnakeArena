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

    private Action OnlineLobby(Panel content, OnlineSession s)
    {
        var (card, players) = OnlineColumns(content);
        card.Controls.Add(Label("Код комнаты", 10, FontStyle.Regular, Theme.Muted, 18, 22, 300));
        var code = Label(s.Code, 24, FontStyle.Bold, Theme.Text, 42, 22, 175);
        code.Name = "RoomCode";
        var copy = new StyledButton("Копировать") { Bounds = new Rectangle(216, 42, 166, 42) };
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(s.Code); copy.Text = "Скопировано"; }
            catch (System.Runtime.InteropServices.ExternalException) { copy.Text = "Повторить"; }
        };
        var status = Label("", 10, FontStyle.Regular, Theme.Muted, 110, 22, 360);
        status.Height = 62;
        var ready = new StyledButton("Готов") { Bounds = new Rectangle(22, 182, 174, 44) };
        var start = new StyledButton("Начать матч", true) { Bounds = new Rectangle(208, 182, 174, 44) };
        var (leave, retry) = RoomButtons(s);
        retry.Bounds = new Rectangle(22, 182, 360, 44);
        leave.Bounds = new Rectangle(22, 238, 360, 42);
        ready.Click += async (_, _) =>
        {
            if (s.Me is { } me) await RoomAction(() => ChangeRoom(s, s.Client.ReadyAsync(s.Code, s.Id, !me.Ready)));
        };
        start.Click += async (_, _) => await RoomAction(() => ChangeRoom(s, s.Client.StartAsync(s.Code, s.Id)));
        var source = InputFrame(OnlineEditor(_onlineDraft, true), 12);
        card.Resize += (_, _) => source.SetBounds(22, 348, 360, Math.Max(1, card.Height - 370));
        card.Controls.AddRange([code, copy, status, ready, start, retry, leave,
            Label("Ваш алгоритм", 11, FontStyle.Bold, Theme.Text, 312, 22, 360), source]);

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
            var list = room.Participants;
            int count = list.Count(p => p.Ready);
            title.Text = $"Игроки    ·    готовы {count} из {list.Count}";
            for (int i = 0; i < slots.Length; ++i)
            {
                var (slot, name, state, details) = slots[i];
                slot.Visible = i < list.Count;
                if (i >= list.Count) continue;
                var p = list[i];
                name.Text = p.Name;
                name.ForeColor = p == s.Me ? Theme.Accent : Theme.Text;
                state.Text = p.Ready ? "Готов" : "Ожидает";
                state.ForeColor = p.Ready ? Theme.Accent : Theme.Muted;
                string role = i == 0 ? "Ведущий" : "Игрок";
                details.Text = $"{role}{(p == s.Me ? " (вы)" : "")}   ·   {p.AlgorithmName}";
            }
            bool allReady = count == list.Count && count >= 2;
            ready.Visible = !s.Disconnected;
            start.Visible = s.IsHost && !s.Disconnected;
            ready.Width = s.IsHost ? 174 : 360;
            ready.Enabled = !_busyOnline && s.Reconnecting == null && !room.Started && s.Me != null;
            start.Enabled = ready.Enabled && allReady;
            ready.Text = s.Me?.Ready == true ? "Снять готовность" : "Готов";
            leave.Enabled = !_busyOnline;
            retry.Visible = s.Disconnected;
            status.ForeColor = s.Reconnecting != null || _onlineError != null ? Theme.Danger : Theme.Muted;
            status.Text = s.Reconnecting ?? _onlineError ?? (room.Started ? "Матч начинается…" :
                list.Count < 2 ? "Передайте код другу. Для старта нужно от 2 до 4 игроков." :
                s.Me?.Ready != true ? "Нажмите «Готов», чтобы подтвердить участие." :
                !allReady ? "Ждём готовности остальных игроков." :
                s.IsHost ? "Все готовы. Можно начинать матч." : "Все готовы. Матч запустит ведущий.");
        };
    }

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
            status.Width = Math.Max(1, again.Left - 12);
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
            var state = update.Result != null ? "матч завершён" : $"ход {update.Room.Tick}";
            status.Text = warning == null ? $"Комната {s.Code}    ·    {state}" : warning;
            status.ForeColor = warning != null ? Theme.Gold : Theme.Accent;
            again.Visible = update.Result != null;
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
