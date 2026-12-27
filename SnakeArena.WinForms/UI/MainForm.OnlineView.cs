using SnakeArena.WinForms.UI.Controls;

namespace SnakeArena.WinForms.UI;

public sealed partial class MainForm
{
    // Выбирает экран подключения, лобби, матча или прерванной игры по состоянию сетевой сессии.
    private Control BuildOnlineGame()
    {
        if (_session is null) _onlineError = null;
        var page = Page("Сетевая игра");
        var content = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(28, 0, 28, 24) };
        ((TableLayoutPanel)page.Tag!).Controls.Add(content, 0, 1);
        int phase = -1;
        Action? refresh = null;
        void Render()
        {
            if (content.IsDisposed || content.Disposing) return;
            int next = _session == null ? 0 : _session.Update.Room.Interruption != null ? 3 : _session.Update.Snapshot == null ? 1 : 2;
            if (next != phase)
            {
                phase = next;
                content.SuspendLayout();
                while (content.Controls.Count > 0) content.Controls[0].Dispose();
                _playerHeader = null;
                _playersPanel = null;
                refresh = next switch
                {
                    0 => OnlineSetup(content),
                    1 => OnlineLobby(content, _session!),
                    3 => OnlineInterrupted(content, _session!),
                    _ => OnlineMatch(content, _session!)
                };
                content.ResumeLayout(true);
            }
            refresh?.Invoke();
        }
        _renderOnline = Render;
        page.Disposed += (_, _) => _renderOnline = null;
        Render();
        return page;
    }

    private static (CardPanel, CardPanel) OnlineColumns(Panel content)
    {
        var left = new CardPanel { Dock = DockStyle.Left, Width = 404, Padding = Padding.Empty, TabIndex = 0 };
        var right = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(22), TabIndex = 1 };
        content.Controls.AddRange([right, new Panel { Dock = DockStyle.Left, Width = 16 }, left]);
        return (left, right);
    }

    private static ScriptEditor OnlineEditor(string text, bool readOnly = false) => new()
    {
        Text = text, ReadOnly = readOnly, BackColor = Theme.Background,
        ForeColor = Theme.Text, Font = Theme.Code(10)
    };

    private Action OnlineSetup(Panel content)
    {
        var (card, editor) = OnlineColumns(content);
        card.Controls.Add(Label("Подключение", 15, FontStyle.Bold, Theme.Text, 22, 22, 360));
        TextBox Field(string key, string caption, string initial, int y, int width)
        {
            card.Controls.Add(Label(caption, 10, FontStyle.Regular, Theme.Muted, y, 22, width));
            var field = new TextBox { Name = key, AccessibleName = caption, Text = initial, BorderStyle = BorderStyle.None,
                BackColor = Theme.SurfaceAlt, ForeColor = Theme.Text, Font = Theme.Font(11) };
            var frame = InputFrame(field, 12);
            frame.Bounds = new Rectangle(22, y + 29, width, 42);
            card.Controls.Add(frame);
            return field;
        }
        var name = Field("PlayerName", "Ваше имя", _onlineName, 65, 360);
        name.MaxLength = 32;
        var address = Field("ServerAddress", "Сервер", _customServer ?? "", 150, 228);
        var internet = new StyledButton("Интернет") { Bounds = new Rectangle(22, 179, 115, 42) };
        var local = new StyledButton("Этот ПК") { Bounds = new Rectangle(145, 179, 107, 42) };
        var changeServer = new StyledButton("") { Bounds = new Rectangle(260, 179, 122, 42) };
        card.Controls.AddRange([internet, local, changeServer]);
        address.PlaceholderText = "http://192.168.1.5:5055";
        void ShowServer()
        {
            bool custom = _customServer != null;
            internet.Visible = local.Visible = !custom;
            internet.Selected = !custom && OnlineAddress != LocalServer;
            local.Selected = !custom && OnlineAddress == LocalServer;
            address.Parent!.Visible = custom;
            changeServer.Text = custom ? "Сбросить" : "Свой адрес";
        }
        ShowServer();
        var create = new StyledButton("Создать комнату", true) { Bounds = new Rectangle(22, 244, 360, 44) };
        card.Controls.Add(create);
        card.Controls.Add(new Panel { BackColor = Theme.Border, Bounds = new Rectangle(22, 312, 360, 1) });
        var code = Field("RoomCode", "Код комнаты · 6 цифр", _joinCode, 332, 202);
        code.MaxLength = 12;
        code.PlaceholderText = "6 цифр";
        var join = new StyledButton("Войти") { Bounds = new Rectangle(236, 361, 146, 42) };
        var spectate = new StyledButton("Войти зрителем") { Bounds = new Rectangle(22, 415, 360, 42) };
        var status = Label("", 10, FontStyle.Regular, Theme.Danger, 467, 22, 360);
        status.Height = 52;
        card.Controls.AddRange([join, spectate, status]);
        void ClearError() { _onlineError = null; status.Text = ""; }
        address.TextChanged += (_, _) => { _customServer = address.Text; ClearError(); };
        internet.Click += (_, _) => { _useLocalServer = false; ShowServer(); ClearError(); };
        local.Click += (_, _) => { _useLocalServer = true; ShowServer(); ClearError(); };
        changeServer.Click += (_, _) =>
        {
            bool edit = _customServer == null;
            address.Clear();
            _useLocalServer = false;
            _customServer = edit ? "" : null;
            ShowServer();
            ClearError();
            if (edit) address.Focus();
        };
        name.TextChanged += (_, _) => { _onlineName = name.Text; ClearError(); };
        code.TextChanged += (_, _) => { _joinCode = code.Text.Trim(); ClearError(); };
        code.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            join.PerformClick();
        };

        var header = new Panel { Dock = DockStyle.Top, Height = 110 };
        header.Controls.Add(Label("Алгоритм змейки", 15, FontStyle.Bold, Theme.Text, 0, 0, 226));
        var choices = new ArenaCombo { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Алгоритм",
            BackColor = Theme.SurfaceAlt, ForeColor = Theme.Text };
        StyleDropDown(choices);
        choices.Items.Add("Свой код");
        choices.Items.AddRange(AvailableAlgorithms().Cast<object>().ToArray());
        choices.SelectedItem = choices.Items.OfType<AlgorithmChoice>().FirstOrDefault(c => c.Key == _onlineKey);
        if (choices.SelectedIndex < 0) { choices.SelectedIndex = 0; _onlineKey = null; _customSource = _onlineDraft; }
        header.Controls.Add(choices);
        header.Resize += (_, _) => choices.SetBounds(0, 48, Math.Max(1, header.Width), 40);
        if (_onlineKey != null)
        {
            try { _onlineDraft = SourceFor(_onlineKey); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _onlineError = "Не удалось прочитать алгоритм. Выберите другой.";
                _onlineKey = null;
                _onlineDraft = _customSource;
                choices.SelectedIndex = 0;
            }
        }
        var script = OnlineEditor(_onlineDraft);
        var blocks = BlockEditor.ShowInMenu ? BlockEditor.ButtonFor(script) : null;
        if (blocks != null)
        {
            blocks.SetBounds(Math.Max(0, header.Width - 104), 0, 104, 36);
            header.Controls.Add(blocks);
            blocks.BringToFront();
            header.Resize += (_, _) => blocks.Left = Math.Max(0, header.Width - blocks.Width);
        }
        var frame = InputFrame(script, 14);
        frame.Dock = DockStyle.Fill;
        editor.Controls.AddRange([frame, header]);
        bool loading = false;
        choices.SelectedIndexChanged += (_, _) =>
        {
            loading = true;
            try
            {
                var key = (choices.SelectedItem as AlgorithmChoice)?.Key;
                var source = key == null ? _customSource : SourceFor(key);
                if (script.Text != source) script.Text = source;
                _onlineKey = key;
                _onlineDraft = script.Text;
                ClearError();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                choices.SelectedIndex = 0;
                status.Text = "Не удалось прочитать алгоритм. Выберите другой.";
            }
            finally { loading = false; }
        };
        script.TextChanged += (_, _) =>
        {
            if (loading) return;
            _customSource = _onlineDraft = script.Text;
            _onlineKey = null;
            choices.SelectedIndex = 0;
            ClearError();
        };
        async Task Connect(bool host)
        {
            await RoomAction(() => EnterRoom(host));
            if (!script.IsDisposed && _onlineError != null && _scriptParser.Parse(script.Text).Diagnostics.FirstOrDefault() is { } error)
                SelectDiagnostic(script, error);
        }
        create.Click += async (_, _) => await Connect(true);
        join.Click += async (_, _) => await Connect(false);
        spectate.Click += async (_, _) => await RoomAction(SpectateRoom);
        return () =>
        {
            if (blocks != null) blocks.Enabled = !_busyOnline;
            address.ReadOnly = name.ReadOnly = code.ReadOnly = script.ReadOnly = _busyOnline;
            internet.Enabled = !_busyOnline && _defaultServer != LocalServer;
            local.Enabled = !_busyOnline;
            choices.Enabled = create.Enabled = join.Enabled = spectate.Enabled = changeServer.Enabled = !_busyOnline;
            status.ForeColor = _onlineError != null ? Theme.Danger : Theme.Muted;
            status.Text = _onlineError ?? (_busyOnline ? "Подключение…" : "");
        };
    }
}
