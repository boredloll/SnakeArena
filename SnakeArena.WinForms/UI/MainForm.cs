using SnakeArena.Core.Algorithms;
using SnakeArena.Core.Game;
using SnakeArena.Core.Models;
using SnakeArena.Core.Storage;
using SnakeArena.Core.Scripting;
using SnakeArena.Core.Statistics;
using SnakeArena.Network.Client;
using SnakeArena.Network.Contracts;
using SnakeArena.WinForms.UI.Controls;

namespace SnakeArena.WinForms.UI;

public sealed partial class MainForm : Form
{
    private readonly ISettingsStore _store;
    private readonly IMatchResultStore _results;
    private MatchResult? _currentResult;
    private MatchResult? _matchSummary;
    private MatchResult? _practiceSummary;
    private MatchResult? _selectedResult;
    private GameEngine? _match;
    private GameEngine? _practice;
    private string? _practiceSource;
    private ScriptController? _practiceController;
    private string[] _practiceLines = [];
    private GameEngine? ActiveEngine => _section switch
    {
        "Тренировка" => _practice,
        "Симуляция" => _match,
        _ => null
    };
    private readonly FlowLayoutPanel _tabs = new() { Dock = DockStyle.Fill, WrapContents = false };
    private static readonly string[] TournamentTabs = ["Новый турнир", "Результаты", "История"];
    private static readonly string[] TrainingTabs = ["Тренировка", "Симуляция"];
    private string _trainingTab = "Тренировка";
    private readonly HashSet<Guid> _seenNetworkResults = [];
    private readonly System.Windows.Forms.Timer _timer = new();
    private readonly Panel _content = new() { Dock = DockStyle.Fill, BackColor = Theme.Background };
    private readonly Label _sectionLabel = Label("", 9, FontStyle.Bold, Theme.Muted, 15, 28, 330);
    private readonly Label _topStatus = new GridLabel();
    private readonly Dictionary<string, StyledButton> _navigation = [];
    private ArenaSettings _settings = new();
    private ArenaSettings? _setupDraft;
    private ArenaBoard? _board;
    private Label? _tickLabel;
    private VerticalStackPanel? _playersPanel;
    private string _section = "Главная";
    private bool _running;
    private RichTextBox? _trainingEditor;
    private Label? _trainingDiagnostics;
    private readonly ScriptParser _scriptParser = new();
    private readonly ScriptStorage _scriptStorage;
    private readonly ScriptStorage _overrides;
    private const string CarefulChoice = BuiltInScript.Careful;
    private const string WallChoice = BuiltInScript.Wall;
    private readonly string[] _playerChoices = [CarefulChoice, WallChoice, CarefulChoice, WallChoice];
    private ComboBox? _trainingScriptNames;
    private string _trainingName = "Мой алгоритм";
    private string _trainingDraft = "# Соберите простой маршрут\nвперед(6)\nвправо\nповторить(3)\n    вперед(4)\n    влево\nконец";
    private ArenaClient? _onlineClient;
    private CancellationTokenSource? _onlineWatch;
    private string? _onlineCode;
    private string? _onlineId;
    private Label? _onlineStatus;
    private Label? _onlinePlayers;
    private string _onlineAddress = "http://127.0.0.1:5055";

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1;
        DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
    }

    public MainForm() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnakeArena")) { }

    internal MainForm(string dataDirectory)
    {
        _store = new JsonSettingsStore(Path.Combine(dataDirectory, "settings.json"));
        _results = new JsonMatchResultStore(Path.Combine(dataDirectory, "Results"));
        _overrides = new ScriptStorage(Path.Combine(dataDirectory, "BuiltIn"));
        _scriptStorage = new ScriptStorage(Path.Combine(dataDirectory, "Scripts"));
        Text = "Snake Arena — турниры алгоритмов";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1100, 700);
        Size = new Size(1320, 820);
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Font(10);
        AutoScaleMode = AutoScaleMode.Dpi;

        try { _settings = _store.Load(); }
        catch (Exception) { _settings = new ArenaSettings(); }
        for (int i = 0; i < Math.Min(4, _settings.PlayerAlgorithms.Count); i++)
            _playerChoices[i] = _settings.PlayerAlgorithms[i];

        var keys = AvailableAlgorithms().Select(choice => choice.Key).ToHashSet();
        for (int i = 0; i < _playerChoices.Length; i++)
            if (!keys.Contains(_playerChoices[i])) _playerChoices[i] = i % 2 == 0 ? CarefulChoice : WallChoice;
        _timer.Interval = _settings.TickMilliseconds;
        _timer.Tick += (_, _) => Advance();

        var sidebar = BuildSidebar();
        var main = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background };
        main.Controls.Add(_content);
        main.Controls.Add(BuildTopbar());
        Controls.Add(main);
        Controls.Add(sidebar);
        Navigate("Главная");
    }

    private Panel BuildSidebar()
    {
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 226, BackColor = Theme.Sidebar, Padding = new Padding(16, 22, 16, 16) };
        var brand = new Label
        {
            Text = "▰  SNAKE ARENA", Dock = DockStyle.Top, Height = 62,
            ForeColor = Theme.Accent, Font = Theme.Font(14, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };
        sidebar.Controls.Add(brand);
        var menu = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, BackColor = Theme.Sidebar,
            Padding = new Padding(0, 22, 0, 0)
        };
        foreach (var name in new[] { "Главная", "Тренировка", "Турнир", "Сетевая игра", "Алгоритмы" })
        {
            var button = new StyledButton(name) { Width = 184, Height = 46, TextAlign = ContentAlignment.MiddleLeft };
            button.Click += (_, _) =>
            {
                string target = name switch
                {
                    "Тренировка" => _trainingTab,
                    "Турнир" => "Новый турнир",
                    _ => name
                };
                if (target != _section) Navigate(target);
            };
            _navigation[name] = button;
            menu.Controls.Add(button);
        }
        sidebar.Controls.Add(menu);
        menu.BringToFront();
        var footer = new Label
        {
            Text = "  S N A K E   /   A R E N A", Dock = DockStyle.Bottom, Height = 36,
            ForeColor = Theme.Muted, Font = Theme.Font(8, FontStyle.Bold)
        };
        sidebar.Controls.Add(footer);
        return sidebar;
    }

    private Panel BuildTopbar()
    {
        var panel = new Panel { Dock = DockStyle.Top, Height = 66, BackColor = Theme.Background, Padding = new Padding(28, 0, 28, 0) };
        _topStatus.Dock = DockStyle.Right;
        _topStatus.Width = 250;
        _topStatus.TextAlign = ContentAlignment.MiddleRight;
        _topStatus.ForeColor = Theme.Accent;
        _topStatus.Font = Theme.Font(9);
        _sectionLabel.TextAlign = ContentAlignment.MiddleLeft;
        panel.Controls.Add(_tabs);
        panel.Controls.Add(_topStatus);
        _sectionLabel.Dock = DockStyle.Left;
        panel.Controls.Add(_sectionLabel);
        return panel;
    }

    private void Navigate(string section, MatchResult? result = null)
    {
        if (_section == "Сетевая игра" && section != _section)
        {
            _onlineWatch?.Cancel();
            _onlineWatch = null;
        }
        if (_running) Pause();
        if (section == "Результаты") _selectedResult = result;
        _section = section;
        string[] tabs = TrainingTabs.Contains(section) ? TrainingTabs :
            TournamentTabs.Contains(section) ? TournamentTabs : [];
        string parent = tabs == TrainingTabs ? "Тренировка" :
            tabs == TournamentTabs ? "Турнир" : section == "Редактор алгоритма" ? "Алгоритмы" : section;
        if (tabs == TrainingTabs) _trainingTab = section;
        _sectionLabel.Text = "АРЕНА    /    " + parent.ToUpperInvariant();
        _sectionLabel.Visible = tabs.Length == 0;
        _tabs.Visible = tabs.Length > 0;
        _tabs.SuspendLayout();
        while (_tabs.Controls.Count > 0) _tabs.Controls[0].Dispose();
        foreach (string tab in tabs)
        {
            var button = new StyledButton(tab == "Тренировка" ? "Редактор" : tab)
            {
                Width = 144, Height = 38, Margin = new Padding(0, 14, 10, 0),
                Selected = tab == section
            };
            button.Click += (_, _) => { if (tab != _section) Navigate(tab); };
            _tabs.Controls.Add(button);
        }
        _tabs.ResumeLayout();
        foreach (var pair in _navigation)
        {
            pair.Value.Selected = pair.Key == parent;
            pair.Value.Invalidate();
        }
        while (_content.Controls.Count > 0) _content.Controls[0].Dispose();
        _board = null;
        _tickLabel = null;
        _playersPanel = null;
        var view = section switch
        {
            "Тренировка" => BuildTraining(),
            "Сетевая игра" => BuildOnlineGame(),
            "Новый турнир" => BuildSetup(),
            "Симуляция" => BuildSimulation(),
            "Алгоритмы" => BuildAlgorithms(),
            "Редактор алгоритма" => BuildAlgorithmEditor(),
            "Результаты" => BuildResults(),
            "История" => BuildHistory(),
            _ => BuildHome()
        };
        view.Dock = DockStyle.Fill;
        _content.Controls.Add(view);
        UpdateStatus();
    }

    private Control BuildHome()
    {
        var column = new VerticalStackPanel();
        var hero = new Arcade();
        var start = new StyledButton("▶   Быстрый старт", true) { Bounds = new Rectangle(28, 211, 176, 48) };
        start.Click += (_, _) => StartNewMatch();
        var setup = new StyledButton("Создать турнир") { Bounds = new Rectangle(216, 211, 166, 48) };
        setup.Click += (_, _) => Navigate("Новый турнир");
        hero.Controls.AddRange([start, setup]);
        column.Controls.Add(hero);

        var stats = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Height = 139 };
        for (int i = 0; i < 3; i++) stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        stats.Controls.Add(StatCard("УЧАСТНИКИ", _settings.ParticipantCount.ToString("00"), "змейки на арене", Theme.Accent));
        stats.Controls.Add(StatCard("ИГРОВОЕ ПОЛЕ", $"{_settings.Width} × {_settings.Height}", "ширина и высота в клетках", Theme.Gold));
        stats.Controls.Add(StatCard("АЛГОРИТМЫ", (BuiltInScript.All.Count + _scriptStorage.ListNames().Count).ToString("00"), "встроенные и сохранённые", Theme.Violet));
        column.Controls.Add(stats);

        var lab = new CardPanel { Height = 104 };
        lab.Controls.Add(Label("Напиши свой алгоритм", 15, FontStyle.Bold, Theme.Text, 18, 20, 460));
        lab.Controls.Add(Label("Проверяй команды по шагам и сохраняй стратегии для турнира.", 10, FontStyle.Regular, Theme.Muted, 56, 20, 510));
        var train = new StyledButton("Тренировка   →") { Size = new Size(172, 44) };
        train.Click += (_, _) => Navigate("Тренировка");
        lab.Resize += (_, _) => train.Location = new Point(lab.Width - 196, 30);
        lab.Controls.Add(train);
        column.Controls.Add(lab);
        return column;
    }

    private Control BuildTraining()
    {
        var page = Page("Тренировка", "Изучайте команды, проверяйте алгоритм и наблюдайте его выполнение");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = Padding.Empty, Padding = new Padding(28, 0, 28, 24), BackColor = Theme.Background };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        ((TableLayoutPanel)page.Tag!).Controls.Add(layout, 0, 1);

        var editorCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(16) };
        var editorHeader = new Panel { Dock = DockStyle.Top, Height = 50, BackColor = Theme.Surface };
        editorHeader.Controls.Add(Label("АЛГОРИТМ", 10, FontStyle.Bold, Theme.Muted, 12, 0, 100));
        _trainingScriptNames = new ArenaCombo
        {
            DropDownStyle = ComboBoxStyle.DropDown, Text = _trainingName,
            BackColor = Theme.SurfaceAlt, ForeColor = Theme.Text, Font = Theme.Font(10)
        };
        _trainingScriptNames.TextChanged += (_, _) => _trainingName = _trainingScriptNames.Text;
        _trainingScriptNames.Items.AddRange(AvailableAlgorithms().Cast<object>().ToArray());
        _trainingScriptNames.SelectedIndexChanged += (_, _) => SafeAction(() =>
        {
            if (_trainingScriptNames.SelectedItem is AlgorithmChoice selected)
            {
                _trainingEditor!.Text = SourceFor(selected.Key);
                _trainingScriptNames.Text = TrainingName(selected.Key);
            }
        });
        var nameFrame = InputFrame(_trainingScriptNames, 8);
        nameFrame.Bounds = new Rectangle(108, 6, 180, 36);
        editorHeader.Resize += (_, _) => nameFrame.Width = Math.Max(120, editorHeader.Width - 108);
        editorHeader.Controls.Add(nameFrame);
        _trainingEditor = new ScriptEditor
        {
            Text = _trainingDraft,
            BackColor = Color.FromArgb(15, 15, 32), ForeColor = Theme.Text,
            Font = new Font("Cascadia Mono", 11)
        };
        var editor = InputFrame(_trainingEditor, 12);
        editor.Dock = DockStyle.Fill;
        editorCard.Controls.Add(editor);
        _trainingEditor.TextChanged += (_, _) => _trainingDraft = _trainingEditor.Text;
        editorCard.Controls.Add(editorHeader);

        var check = new StyledButton("Проверить", true) { Width = 120, Height = 36 };
        check.Click += (_, _) => ValidateTraining();
        var save = new StyledButton("Сохранить", false) { Width = 120, Height = 36 };
        save.Click += (_, _) => SaveTraining();

        _trainingDiagnostics = Label("Tab / Shift+Tab — отступы. Ctrl+Shift+F — выровнять код.", 9, FontStyle.Regular, Theme.Muted, 0, 0, 380);
        _trainingDiagnostics.Dock = DockStyle.Bottom;
        _trainingDiagnostics.Height = 48;
        _trainingDiagnostics.Padding = new Padding(0, 8, 0, 0);
        editorCard.Controls.Add(_trainingDiagnostics);
        editor.BringToFront();
        editorCard.Margin = new Padding(0,0,12,0);

        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        layout.Controls.Add(editorCard, 0, 0);
        var editorActions = ButtonRow(check, save);
        editorActions.Margin = editorCard.Margin;
        layout.Controls.Add(editorActions, 0, 1);

        var boardCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(8), Margin = Padding.Empty };
        _board = new ArenaBoard();
        boardCard.Controls.Add(_board);
        layout.Controls.Add(boardCard, 1, 0);
        var run = new StyledButton("Запустить", true) { Width = 120, Height = 42 };
        run.Click += (_, _) => StartTraining();
        var pause = new StyledButton("Пауза") { Width = 100, Height = 42 };
        pause.Click += (_, _) => Pause();
        var step = new StyledButton("Шаг") { Width = 90, Height = 42 };
        step.Click += (_, _) => SafeAction(() =>
        {
            Pause();
            if (_practiceSource != _trainingDraft || _practice is null || _practice.IsFinished)
                InitializeTrainingPreview();
            Advance();
        });
        layout.Controls.Add(ButtonRow(run, pause, step), 1, 1);
        if (_practice is null || _practiceSource != _trainingDraft) InitializeTrainingPreview();
        else RefreshSimulation();
        return page;
    }

    private Control BuildOnlineGame()
    {
        var page = Page("Сетевая игра", "Создайте комнату или подключитесь к серверу по адресу");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            Margin = Padding.Empty, Padding = new Padding(28, 0, 28, 24), BackColor = Theme.Background };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 438));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
        ((TableLayoutPanel)page.Tag!).Controls.Add(layout, 0, 1);
        var card = new CardPanel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0, 0, 12, 0), Padding = Padding.Empty };
        card.Controls.Add(Label("КОМНАТА", 11, FontStyle.Bold, Theme.Accent, 16, 20, 354));
        TextBox Field(string caption, string initial, int y)
        {
            card.Controls.Add(Label(caption, 9, FontStyle.Bold, Theme.Muted, y, 20, 354));
            var field = new TextBox { Text = initial,
                BackColor = Theme.SurfaceAlt, ForeColor = Theme.Text, BorderStyle = BorderStyle.None,
                Font = Theme.Font(10) };
            var frame = InputFrame(field, 10);
            frame.Bounds = new Rectangle(20, y + 26, 368, 36);
            card.Controls.Add(frame);
            return field;
        }
        var address = Field("Адрес сервера", _onlineAddress, 55);
        var name = Field("Имя участника", "Участник", 130);
        var code = Field("Код комнаты (для подключения)", _onlineCode ?? "", 205);
        card.Controls.Add(Label("Алгоритм", 9, FontStyle.Bold, Theme.Muted, 284, 20, 96));
        var savedAlgorithms = new ArenaCombo
        {
            Location = new Point(120, 278), Size = new Size(268, 28),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Theme.SurfaceAlt, ForeColor = Theme.Text, Font = Theme.Font(9)
        };
        StyleDropDown(savedAlgorithms);
        savedAlgorithms.Items.AddRange(AvailableAlgorithms().Cast<object>().ToArray());
        card.Controls.Add(savedAlgorithms);
        var script = new ScriptEditor { Text = "вперед(4)\nвправо",
            BackColor = Color.FromArgb(15, 15, 32), ForeColor = Theme.Text, BorderStyle = BorderStyle.None,
            Font = new Font("Cascadia Mono", 10) };
        var scriptFrame = InputFrame(script, 10);
        scriptFrame.Bounds = new Rectangle(20, 318, 368, 96);
        card.Controls.Add(scriptFrame);
        savedAlgorithms.SelectedIndexChanged += (_, _) => SafeAction(() =>
        {
            if (savedAlgorithms.SelectedItem is AlgorithmChoice selected)
                script.Text = SourceFor(selected.Key);
        });
        var create = new StyledButton("Создать", true) { Location = new Point(20, 426), Size = new Size(116, 42) };
        var join = new StyledButton("Войти") { Location = new Point(146, 426), Size = new Size(116, 42) };
        var ready = new StyledButton("Готов") { Location = new Point(272, 426), Size = new Size(116, 42) };
        var start = new StyledButton("Начать матч", true) { Location = new Point(20, 478), Size = new Size(368, 42) };
        create.Click += async (_, _) => await OnlineAction(async () =>
        {
            Connect(address.Text);
            var joined = await _onlineClient!.CreateAsync(name.Text, script.Text);
            _onlineCode = joined.Room.Code; _onlineId = joined.ParticipantId; code.Text = _onlineCode;
            StartWatching();
        });
        join.Click += async (_, _) => await OnlineAction(async () =>
        {
            Connect(address.Text);
            var joined = await _onlineClient!.JoinAsync(code.Text.Trim(), name.Text, script.Text);
            _onlineCode = joined.Room.Code; _onlineId = joined.ParticipantId;
            StartWatching();
        });
        ready.Click += async (_, _) => await OnlineAction(async () =>
        {
            RequireOnline();
            await _onlineClient!.ReadyAsync(_onlineCode!, _onlineId!, true);
        });
        start.Click += async (_, _) => await OnlineAction(async () =>
        {
            RequireOnline();
            await _onlineClient!.StartAsync(_onlineCode!, _onlineId!);
        });
        card.Controls.AddRange([create, join, ready, start]);
        card.ClientSizeChanged += (_, _) =>
        {
            int width = Math.Max(368, card.ClientSize.Width - 40);
            foreach (var frame in card.Controls.OfType<Panel>()) frame.Width = width;
            savedAlgorithms.Width = width - 100;
            start.Width = width;
            int third = (width - 20) / 3;
            create.Width = join.Width = third;
            join.Left = create.Right + 10;
            ready.Left = join.Right + 10;
            ready.Width = start.Right - ready.Left;
        };
        _onlineStatus = Label("Запустите сервер и создайте комнату.", 10, FontStyle.Regular, Theme.Muted, 520, 18, 340);
        _onlineStatus.Height = 48;
        _onlineStatus.Dock = DockStyle.Top;
        _onlinePlayers = Label("", 10, FontStyle.Regular, Theme.Text, 560, 18, 340);
        _onlinePlayers.Height = 82;
        _onlinePlayers.Dock = DockStyle.Top;
        layout.Controls.Add(card, 0, 0);
        var board = new CardPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(20) };
        _board = new ArenaBoard();
        board.Controls.Add(_board);
        board.Controls.Add(_onlinePlayers);
        board.Controls.Add(_onlineStatus);
        layout.Controls.Add(board, 1, 0);
        if (_onlineCode is not null && _onlineClient is not null) StartWatching();
        return page;
    }

    private void Connect(string address)
    {
        _onlineWatch?.Cancel();
        _onlineClient?.Dispose();
        _onlineAddress = address;
        _onlineClient = new ArenaClient(address);
    }

    private void RequireOnline()
    {
        if (_onlineClient is null || _onlineCode is null || _onlineId is null)
            throw new InvalidOperationException("Сначала создайте комнату или войдите в неё.");
    }

    private void StartWatching()
    {
        RequireOnline();
        _onlineWatch?.Cancel();
        _onlineWatch = new CancellationTokenSource();
        var token = _onlineWatch.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await _onlineClient!.WatchAsync(_onlineCode!, update =>
                {
                    if (!IsDisposed && IsHandleCreated) BeginInvoke(() => { if (!token.IsCancellationRequested) ShowOnlineUpdate(update); });
                }, token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (!IsDisposed && IsHandleCreated) BeginInvoke(() =>
                { if (_onlineStatus is not null) _onlineStatus.Text = "Соединение прервано: " + ex.Message; });
            }
        }, token);
    }

    private void ShowOnlineUpdate(RoomUpdate update)
    {
        if (_section != "Сетевая игра") return;
        if (_onlineStatus is not null)
            _onlineStatus.Text = update.Room.Finished ? $"Комната {update.Room.Code} · матч завершён" :
                update.Room.Started ? $"Комната {update.Room.Code} · тик {update.Room.Tick}" :
                $"Комната {update.Room.Code} · ожидание участников";
        if (_onlinePlayers is not null)
            _onlinePlayers.Text = string.Join(Environment.NewLine,
                update.Room.Participants.Select(p => $"{p.Name}: {(p.Ready ? "готов" : "ожидает")}"));
        if (_onlinePlayers is not null) _onlinePlayers.Visible = !update.Room.Started;
        if (update.Snapshot is not null) _board?.Show(update.Snapshot);
        if (update.Result is { } final)
        {
            _currentResult = final;
            ShowFinish(final, null);
            if (!_seenNetworkResults.Contains(final.Id))
                SafeAction(() => { _results.Save(final); _seenNetworkResults.Add(final.Id); });
        }
    }

    private void ShowFinish(MatchResult result, Action? replay, bool animate = true)
    {
        _board?.Finish(result, () => Navigate("Результаты", result), replay, animate);
    }

    private async Task OnlineAction(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Сетевая игра", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void InitializeTrainingPreview()
    {
        var settings = _settings.Copy();
        settings.ParticipantCount = 1;
        var parse = _scriptParser.Parse(_trainingDraft);
        _practice = null;
        _practiceSummary = null;
        if (parse.Program is null)
        {
            ValidateTraining();
            return;
        }
        var controller = new ScriptController("Тренировочный скрипт", parse.Program);
        _practiceController = controller;
        _practice = new GameEngine(settings, [new Participant("Мой алгоритм", "#4FD8B0", controller)]);
        _practiceSource = _trainingDraft;
        _practiceLines = _trainingDraft.Split('\n');
        RefreshSimulation();
    }

    private void ValidateTraining()
    {
        var parse = _scriptParser.Parse(_trainingEditor?.Text ?? string.Empty);
        if (_trainingDiagnostics is null) return;
        _trainingDiagnostics.Text = parse.Diagnostics.Count == 0
            ? "✓ Синтаксис корректен. Алгоритм готов к запуску."
            : string.Join("  ", parse.Diagnostics.Take(3));
        _trainingDiagnostics.ForeColor = parse.Diagnostics.Count == 0 ? Theme.Accent : Theme.Danger;
    }

    private static string TrainingName(string key) =>
        BuiltIn(key) is { } item ? item.Name + " (копия)" : key[7..];

    private void SaveTraining()
    {
        SafeAction(() =>
        {
            var name = _trainingScriptNames?.Text.Trim() ?? _trainingName;
            if (_scriptParser.Parse(_trainingDraft).Program is null) { ValidateTraining(); return; }
            if (_scriptStorage.ListNames().Contains(name, StringComparer.OrdinalIgnoreCase) &&
                MessageBox.Show(this, $"Заменить алгоритм «{name}»?", "Библиотека",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _scriptStorage.Save(name, _trainingDraft);
            InvalidateMatchPreview();
            _trainingName = name;
            if (_trainingScriptNames is not null)
            {
                _trainingScriptNames.Items.Clear();
                _trainingScriptNames.Items.AddRange(AvailableAlgorithms().Cast<object>().ToArray());
                _trainingScriptNames.Text = name;
            }
            if (_trainingDiagnostics is not null) { _trainingDiagnostics.Text = "✓ Алгоритм сохранён в локальной библиотеке."; _trainingDiagnostics.ForeColor = Theme.Accent; }
        });
    }

    private void StartTraining()
    {
        SafeAction(() =>
        {
            bool restart = _running || _practice is null || _practice.IsFinished || _practiceSource != _trainingDraft;
            Pause();
            if (restart) InitializeTrainingPreview();
            Resume();
        });
    }

    private Control BuildSetup()
    {
        var page = Page("Новый турнир", "Можно сразу запустить матч или выбрать свои настройки и стратегии.");
        var column = PageBody(page);
        var settings = new TableLayoutPanel { Height = 396, ColumnCount = 2, RowCount = 1 };
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 477));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0,0,12,0) };
        card.Controls.Add(Label("Параметры матча", 15, FontStyle.Bold, Theme.Text, 20, 20, 425));
        card.Controls.Add(Label("Выберите размеры поля и количество змеек.", 10,
            FontStyle.Regular, Theme.Muted, 54, 20, 425));

        var draft = _setupDraft ??= _settings.Copy();
        var width = Input(card, "Ширина поля", draft.Width, 16, 80, 84, 20);
        var height = Input(card, "Высота поля", draft.Height, 12, 60, 84, 245);
        var players = Input(card, "Количество участников", draft.ParticipantCount, 2, 4, 160, 20, 425);

        var toggle = new StyledButton("Расширенные настройки  ▾") { Bounds = new Rectangle(20, 240, 425, 42) };
        var advanced = new Panel { Bounds = new Rectangle(20, 294, 425, 64), Visible = false };
        var speed = Input(advanced, "Интервал тика (мс)", draft.TickMilliseconds, 40, 1000, 0, 0);
        var maxTicks = Input(advanced, "Лимит тиков", draft.MaxTicks, 50, 10000, 0, 225);
        var reset = new StyledButton("По умолчанию") { Bounds = new Rectangle(290, 240, 155, 42), Visible = false };
        reset.Click += (_, _) =>
        {
            var defaults = new ArenaSettings();
            speed.Value = defaults.TickMilliseconds;
            maxTicks.Value = defaults.MaxTicks;
        };
        card.Controls.AddRange([toggle, reset, advanced]);
        var save = new StyledButton("Сохранить настройки") { Size = new Size(200, 44) };
        var run = new StyledButton("Запустить матч", true) { Size = new Size(200, 44) };
        void ReadInputs()
        {
            draft.Width = (int)width.Value;
            draft.Height = (int)height.Value;
            draft.ParticipantCount = (int)players.Value;
            draft.TickMilliseconds = (int)speed.Value;
            draft.MaxTicks = (int)maxTicks.Value;
        }
        foreach (var input in new[] { width, height, players, speed, maxTicks })
            input.ValueChanged += (_, _) => ReadInputs();

        void Apply()
        {
            ReadInputs();
            draft.PlayerAlgorithms = [.. _playerChoices];
            foreach (var key in draft.PlayerAlgorithms.Take(draft.ParticipantCount))
                _ = ControllerFor(key);
            _store.Save(draft);
            _settings = draft.Copy();
            _timer.Interval = _settings.TickMilliseconds;
            InvalidateMatchPreview();
        }
        save.Click += (_, _) => SafeAction(() => { Apply(); MessageBox.Show(this, "Настройки сохранены.", "Snake Arena"); });
        run.Click += (_, _) => SafeAction(() => { Apply(); StartNewMatch(); });
        card.Controls.Add(save);
        card.Controls.Add(run);
        settings.Controls.Add(card);
        column.Controls.Add(settings);

        var algorithms = new CardPanel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        algorithms.Controls.Add(Label("Алгоритмы участников", 15, FontStyle.Bold, Theme.Text, 20, 20, 270));
        algorithms.Controls.Add(Label("Выберите стратегию для каждой змейки.", 10,
            FontStyle.Regular, Theme.Muted, 54, 20, 270));
        var rows = new List<Panel>();
        var available = AvailableAlgorithms();
        for (int i = 0; i < 4; i++)
        {
            int playerIndex = i;
            var row = new Panel { Location = new Point(20, 84 + i * 76), Height = 64 };
            row.Controls.Add(Label($"Участник {i + 1}", 10, FontStyle.Bold, Theme.Text, 0, 0, 180));
            var choice = new ArenaCombo
            {
                Location = new Point(0, 26), Size = new Size(260, 30),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Theme.SurfaceAlt, ForeColor = Theme.Text, Font = Theme.Font(10)
            };
            row.Resize += (_, _) => choice.Width = row.ClientSize.Width;
            StyleDropDown(choice);
            choice.Items.AddRange(available.Cast<object>().ToArray());
            choice.SelectedItem = choice.Items.Cast<AlgorithmChoice>().FirstOrDefault(x => x.Key == _playerChoices[i]);
            if (choice.SelectedIndex < 0) choice.SelectedItem = available.First(x => x.Key == (i % 2 == 0 ? CarefulChoice : WallChoice));
            _playerChoices[i] = ((AlgorithmChoice)choice.SelectedItem!).Key;

            choice.SelectedIndexChanged += (_, _) =>
            {
                if (choice.SelectedItem is AlgorithmChoice selected) _playerChoices[playerIndex] = selected.Key;
            };
            row.Controls.Add(choice);
            rows.Add(row);
            algorithms.Controls.Add(row);
        }
        algorithms.Resize += (_, _) =>
        {
            foreach (var row in rows) row.Width = Math.Max(100, algorithms.ClientSize.Width - 40);
        };
        settings.Controls.Add(algorithms);

        bool expanded = false;
        void UpdateLayout()
        {
            for (int i = 0; i < rows.Count; i++) rows[i].Visible = i < players.Value;
            toggle.Text = expanded ? "Расширенные настройки  ▴" : "Расширенные настройки  ▾";
            toggle.Width = expanded ? 258 : 425;
            advanced.Visible = reset.Visible = expanded;
            settings.Height = expanded ? 438 : players.Value == 4 ? 396 : 366;
            save.Location = new Point(20, settings.Height - 64);
            run.Location = new Point(245, settings.Height - 64);
        }
        players.ValueChanged += (_, _) => UpdateLayout();
        toggle.Click += (_, _) => { expanded = !expanded; UpdateLayout(); };
        UpdateLayout();

        var info = new CardPanel { Dock = DockStyle.Top, Height = 118 };
        info.Controls.Add(Label("Библиотека алгоритмов", 14, FontStyle.Bold, Theme.Text, 20, 20, 600));
        info.Controls.Add(Label("Напишите стратегию и выберите её в списке участников.",
            10, FontStyle.Regular, Theme.Muted, 60, 20, 490));
        var library = new StyledButton("Мои алгоритмы") { Size = new Size(180, 42) };
        info.Resize += (_, _) => library.Location = new Point(info.Width - 200, 38);
        library.Click += (_, _) => Navigate("Алгоритмы");
        info.Controls.Add(library);
        column.Controls.Add(info);
        return page;
    }

    private Control BuildSimulation()
    {
        var page = Page("Симуляция", "Наблюдайте за ходом матча и управляйте игровыми тиками");
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2,
            BackColor = Theme.Background, Margin = Padding.Empty, Padding = new Padding(28, 0, 28, 24)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 290));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        ((TableLayoutPanel)page.Tag!).Controls.Add(root, 0, 1);

        var start = new StyledButton("Старт", true) { Width = 90 };
        start.Click += (_, _) => { if (ActiveEngine is null || ActiveEngine.IsFinished) StartNewMatch(); else Resume(); };
        var pause = new StyledButton("Пауза") { Width = 90 };
        pause.Click += (_, _) => Pause();
        var step = new StyledButton("Шаг") { Width = 90 };
        step.Click += (_, _) => SafeAction(() => { Pause(); if (_match is null || _match.IsFinished) CreateMatch(); Advance(); });
        var restart = new StyledButton("Заново") { Width = 100 };
        restart.Click += (_, _) => StartNewMatch();
        var stop = new StyledButton("Стоп") { Width = 90 };
        stop.Click += (_, _) => { Pause(); _match = null; Navigate("Симуляция"); };
        var toolbar = ButtonRow(start, pause, step, restart, stop);
        toolbar.Margin = new Padding(0, 0, 12, 20);
        root.Controls.Add(toolbar, 0, 0);

        _tickLabel = Label("ТИК 0000", 11, FontStyle.Bold, Theme.Accent, 22, 0, 180);
        _tickLabel.Dock = DockStyle.Fill;
        _tickLabel.Margin = new Padding(0,14,0,20);
        _tickLabel.TextAlign = ContentAlignment.MiddleRight;
        root.Controls.Add(_tickLabel, 1, 0);

        var boardCard = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0,0,12,0), Padding = new Padding(8) };
        _board = new ArenaBoard();
        boardCard.Controls.Add(_board);
        root.Controls.Add(boardCard, 0, 1);
        var playerCard = new CardPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(16) };
        var playerHeader = Label("УЧАСТНИКИ", 10, FontStyle.Bold, Theme.Muted, 14, 12, 220);
        _playersPanel = new VerticalStackPanel(0) { BackColor = Theme.Surface };
        playerCard.Controls.Add(_playersPanel);
        playerCard.Controls.Add(playerHeader);
        playerHeader.Dock = DockStyle.Top;
        _playersPanel.BringToFront();
        root.Controls.Add(playerCard, 1, 1);

        if (_match is null) SafeAction(CreateMatch);
        RefreshSimulation();
        return page;
    }

    private Control BuildResults()
    {
        var page = Page("Результаты матча", "Итоговая таблица и показатели участников");
        var column = PageBody(page);
        var selected = _selectedResult ?? _currentResult;
        if (selected is null)
        {
            try { selected = _results.List().FirstOrDefault(); }
            catch (Exception ex)
            {
                var error = new CardPanel { Height = 110 };
                error.Controls.Add(Label("Не удалось загрузить результаты: " + ex.Message,
                    10, FontStyle.Regular, Theme.Danger, 20, 20, 710));
                column.Controls.Add(error);
                return page;
            }
        }
        if (selected is null)
        {
            var empty = new CardPanel { Dock = DockStyle.Top, Height = 175 };
            empty.Controls.Add(Label("Нет выбранного результата", 18, FontStyle.Bold, Theme.Text, 24, 20, 700));
            empty.Controls.Add(Label("Завершите матч или выберите запись в истории.",
                10, FontStyle.Regular, Theme.Muted, 69, 20, 700));
            var open = new StyledButton("Открыть историю", true) { Location = new Point(20, 110), Size = new Size(210, 42) };
            open.Click += (_, _) => Navigate("История");
            empty.Controls.Add(open);
            column.Controls.Add(empty);
            return page;
        }
        var winner = new CardPanel { Dock = DockStyle.Top, Height = 130 };
        winner.Controls.Add(Label("ИТОГ МАТЧА", 10, FontStyle.Bold, Theme.Gold, 18, 20, 500));
        winner.Controls.Add(Label(selected.Winner, 23, FontStyle.Bold, Theme.Text, 44, 20, 700));
        winner.Controls.Add(Label($"{selected.Mode}  •  {selected.FinishedAt.ToLocalTime():dd.MM.yyyy HH:mm}  •  {selected.Ticks} тиков",
            10, FontStyle.Regular, Theme.Muted, 90, 20, 700));
        column.Controls.Add(winner);
        foreach (var result in selected.Players)
        {
            var row = new CardPanel { Dock = DockStyle.Top, Height = 112 };
            row.Controls.Add(Label($"{result.Place:00}    {result.Name}", 13, FontStyle.Bold,
                ColorTranslator.FromHtml(result.ColorHex), 12, 20, 700));
            row.Controls.Add(Label($"{result.Score} очков  •  длина {result.Length}  •  {result.TicksSurvived} тиков  •  еда {result.FoodEaten}  •  бонусы {result.BonusesCollected}",
                10, FontStyle.Regular, Theme.Text, 46, 20, 730));
            row.Controls.Add(Label(result.EliminationReason, 9, FontStyle.Regular, Theme.Muted, 74, 20, 730));
            column.Controls.Add(row);
        }
        var history = new StyledButton("Все матчи", true) { Width = 180, Height = 46 };
        history.Click += (_, _) => Navigate("История");
        column.Controls.Add(history);
        return page;
    }

    private Control BuildHistory()
    {
        var page = Page("История матчей", "Сохранённые результаты локальных, тренировочных и сетевых игр");
        var column = PageBody(page);
        var sync = new StyledButton("Загрузить результаты с сервера", true) { Height = 46 };
        sync.Click += async (_, _) => await OnlineAction(async () =>
        {
            using var client = new ArenaClient(_onlineAddress);
            foreach (var match in await client.ListResultsAsync()) _results.Save(match);
            Navigate("История");
        });
        column.Controls.Add(sync);
        try
        {
            var matches = _results.List();
            if (matches.Count == 0)
            {
                var empty = new CardPanel { Height = 120 };
                empty.Controls.Add(Label("Пока нет завершённых матчей.", 14, FontStyle.Bold, Theme.Muted, 20, 18, 700));
                column.Controls.Add(empty);
            }
            foreach (var match in matches)
            {
                var row = new CardPanel { Height = 96 };
                row.Controls.Add(Label($"{match.FinishedAt.ToLocalTime():dd.MM.yyyy HH:mm}   •   {match.Mode}",
                    11, FontStyle.Bold, Theme.Text, 16, 20, 650));
                row.Controls.Add(Label($"Итог: {match.Winner}   •   {match.Players.Count} участников   •   {match.Ticks} тиков",
                    10, FontStyle.Regular, Theme.Muted, 50, 20, 700));
                var open = new StyledButton("Открыть") { Size = new Size(130, 42) };
                row.Resize += (_, _) =>
                {
                    open.Location = new Point(row.ClientSize.Width - 150, 27);
                    foreach (var label in row.Controls.OfType<Label>())
                        label.Width = Math.Max(1, open.Left - label.Left - 12);
                };
                open.Click += (_, _) => Navigate("Результаты", match);
                row.Controls.Add(open);
                column.Controls.Add(row);
            }
        }
        catch (Exception ex)
        {
            var error = new CardPanel { Height = 120 };
            error.Controls.Add(Label("Не удалось прочитать историю: " + ex.Message,
                10, FontStyle.Regular, Theme.Danger, 20, 18, 850));
            column.Controls.Add(error);
        }
        return page;
    }

    private void CreateMatch()
    {
        if (_settings.ParticipantCount < 2) _settings.ParticipantCount = 4;
        _selectedResult = null;
        var colors = new[] { "#4FD8B0", "#F5A86C", "#8BA7FF", "#DE8CED" };
        var participants = Enumerable.Range(0, _settings.ParticipantCount)
            .Select(i =>
            {
                var controller = ControllerFor(_playerChoices[i]);
                return new Participant($"{i + 1} · {controller.Name}", colors[i], controller);
            })
            .ToArray();
        _match = new GameEngine(_settings, participants);
        _matchSummary = null;
    }

    private IReadOnlyList<AlgorithmChoice> AvailableAlgorithms() =>
    [
        .. _scriptStorage.ListNames().Select(name => new AlgorithmChoice("script:" + name, name + " · мой")),
        .. BuiltInScript.All.Select(item => new AlgorithmChoice(item.Key, item.Name + " · встроенный"))
    ];

    private static BuiltInScript? BuiltIn(string key) => BuiltInScript.All.FirstOrDefault(x => x.Key == key);

    private string SourceFor(string key)
    {
        if (BuiltIn(key) is { } item)
        {
            try { return _overrides.LoadNamed(item.Name).ReplaceLineEndings("\n"); }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return item.Original;
            }
        }
        if (key.StartsWith("script:", StringComparison.Ordinal)) return _scriptStorage.LoadNamed(key[7..]);
        throw new InvalidOperationException("Неизвестный алгоритм участника.");
    }

    private IAlgorithmController ControllerFor(string key)
    {
        var parsed = _scriptParser.Parse(SourceFor(key));
        var name = BuiltIn(key)?.Name ?? key[7..];
        if (parsed.Program is null)
            throw new InvalidOperationException($"Алгоритм «{name}»: {parsed.Diagnostics[0]}");
        return new ScriptController(name, parsed.Program);
    }

    private sealed record AlgorithmChoice(string Key, string Caption)
    {
        public override string ToString() => Caption;
    }

    private void StartNewMatch()
    {
        SafeAction(() =>
        {
            Pause();
            if (_settings.ParticipantCount < 2) _settings.ParticipantCount = 4;
            CreateMatch();
            Navigate("Симуляция");
            Resume();
        });
    }

    private void Resume()
    {
        if (ActiveEngine is null || ActiveEngine.IsFinished) return;
        _timer.Interval = _settings.TickMilliseconds;
        _running = true;
        _timer.Start();
        UpdateStatus();
    }

    private void Pause()
    {
        _timer.Stop();
        _running = false;
        UpdateStatus();
    }

    private void Advance()
    {
        if (ActiveEngine is null || ActiveEngine.IsFinished) return;
        SafeAction(() =>
        {
            ActiveEngine.Step();
            RefreshSimulation();
            if (ActiveEngine.IsFinished)
            {
                Pause();
                bool training = _section == "Тренировка";
                var result = MatchResult.FromSnapshot(ActiveEngine.Snapshot(), training ? "Тренировка" : "Локальный матч");
                _currentResult = result;
                _selectedResult = null;
                if (training) _practiceSummary = result;
                else _matchSummary = result;
                ShowFinish(result, training ? StartTraining : StartNewMatch);
                _results.Save(result);
            }
        });
    }

    private void RefreshSimulation()
    {
        if (ActiveEngine is null) return;
        var snapshot = ActiveEngine.Snapshot();
        _board?.Show(snapshot);
        if (snapshot.IsFinished)
        {
            bool training = _section == "Тренировка";
            if ((training ? _practiceSummary : _matchSummary) is { } summary)
                ShowFinish(summary, training ? StartTraining : StartNewMatch, animate: false);
        }
        if (_section == "Тренировка" && _practiceController is { CurrentLine: > 0 } script &&
            _trainingDiagnostics is not null && _practiceSource == _trainingDraft)
        {
            var command = _practiceLines[script.CurrentLine - 1].Trim();
            _trainingDiagnostics.ForeColor = Theme.Accent;
            _trainingDiagnostics.Text = $"Тик {snapshot.Tick}   ·   Строка {script.CurrentLine}   ·   {command}";
        }
        if (_tickLabel is not null) _tickLabel.Text = $"ТИК {snapshot.Tick:0000}";
        if (_playersPanel is not null)
        {
            var cards = _playersPanel.Controls;
            while (cards.Count > snapshot.Snakes.Count) cards[0].Dispose();
            for (int i = 0; i < snapshot.Snakes.Count; i++)
            {
                if (i == cards.Count)
                {
                    var card = new CardPanel { BackColor = Theme.SurfaceAlt, Height = 110 };
                    card.Controls.Add(Label("", 11, FontStyle.Bold, Theme.Text, 8, 12, 200));
                    card.Controls.Add(Label("", 9, FontStyle.Regular, Theme.Text, 36, 12, 200));
                    card.Controls.Add(Label("", 9, FontStyle.Regular, Theme.Muted, 62, 12, 200));
                    foreach (Control label in card.Controls) label.Height = 24;
                    card.Controls[2].Height = 42;
                    cards.Add(card);
                }
                var snake = snapshot.Snakes[i];
                var labels = cards[i].Controls;
                labels[0].Text = "●  " + snake.Name;
                labels[0].ForeColor = ColorTranslator.FromHtml(snake.ColorHex);
                labels[1].Text = $"{snake.Score} очков  •  длина {snake.Length}";
                labels[2].Text = snake.IsActive && !snapshot.IsFinished ? "На арене" : snake.EliminationReason;
                labels[2].ForeColor = snake.IsActive ? Theme.Muted : Theme.Danger;
            }
        }
        UpdateStatus();
    }

    private void UpdateStatus() => _topStatus.Text = !TrainingTabs.Contains(_section) ? "" : _running ? "●  МАТЧ ИДЁТ" :
        ActiveEngine?.IsFinished == true ? (_section == "Тренировка" ? "●  ТРЕНИРОВКА ЗАВЕРШЕНА" : "●  МАТЧ ЗАВЕРШЁН") :
        ActiveEngine?.Tick > 0 ? "●  ПАУЗА" : "●  ГОТОВО К ЗАПУСКУ";

    private void SafeAction(Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            Pause();
            MessageBox.Show(this, ex.Message, "Не удалось выполнить действие", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static Panel Page(string title, string subtitle)
    {
        var page = new Panel { BackColor = Theme.Background };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Background };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.Controls.Add(layout);
        page.Tag = layout;
        var head = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        head.Controls.Add(Label(title, 22, FontStyle.Bold, Theme.Text, 0, 28, 760));
        head.Controls.Add(Label(subtitle, 10, FontStyle.Regular, Theme.Muted, 44, 28, 760));
        layout.Controls.Add(head, 0, 0);
        return page;
    }

    private static VerticalStackPanel PageBody(Panel page)
    {
        var body = new VerticalStackPanel { Margin = Padding.Empty };
        ((TableLayoutPanel)page.Tag!).Controls.Add(body, 0, 1);
        return body;
    }

    private static CardPanel StatCard(string title, string value, string caption, Color color)
    {
        var card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0,0,color == Theme.Violet ? 0 : 12,0) };
        card.Controls.Add(Label(title, 9, FontStyle.Bold, Theme.Muted, 15, 20, 200));
        card.Controls.Add(Label(value, 23, FontStyle.Bold, color, 41, 20, 210));
        card.Controls.Add(Label(caption, 9, FontStyle.Regular, Theme.Muted, 99, 20, 220));
        return card;
    }

    private static Label Label(string text, float size, FontStyle style, Color color, int y, int x, int width) => new GridLabel()
    {
        Text = text, Font = Theme.Font(size, style), ForeColor = color,
        BackColor = Color.Transparent, AutoSize = false, Location = new Point(x, y),
        Size = new Size(width, size >= 20 ? 44 : size >= 13 ? 30 : 24), AutoEllipsis = true, UseMnemonic = false
    };

    private static Panel InputFrame(Control input, int inset)
    {
        var frame = new Panel { BackColor = input.BackColor, Padding = new Padding(inset) };
        if (input is RichTextBox) input.Dock = DockStyle.Fill;
        else
        {
            void Fit() => input.SetBounds(inset, (frame.Height - input.Height) / 2,
                Math.Max(1, frame.Width - 2 * inset), input.Height);
            frame.Resize += (_, _) => Fit();
            input.HandleCreated += (_, _) => Fit();
        }
        frame.Controls.Add(input);
        frame.Click += (_, _) => input.Focus();
        return frame;
    }

    private static TableLayoutPanel ButtonRow(params StyledButton[] buttons)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty,
            ColumnCount = buttons.Length, RowCount = 1, Padding = new Padding(0, 14, 0, 0) };
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (int i = 0; i < buttons.Length; i++)
        {
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / buttons.Length));
            buttons[i].Dock = DockStyle.Fill;
            buttons[i].Margin = new Padding(i == 0 ? 0 : 5, 0, i == buttons.Length - 1 ? 0 : 5, 0);
            row.Controls.Add(buttons[i], i, 0);
        }
        return row;
    }

    private static NumericUpDown Input(Control parent, string caption, int value, int minimum, int maximum, int y, int x, int fieldWidth = 200)
    {
        parent.Controls.Add(Label(caption, 10, FontStyle.Bold, Theme.Muted, y, x, fieldWidth));
        var input = new ArenaNumber
        {
            Minimum = minimum, Maximum = maximum, Value = Math.Clamp(value, minimum, maximum),

            Font = Theme.Font(13, FontStyle.Bold), BackColor = Theme.SurfaceAlt,
            ForeColor = Theme.Text, BorderStyle = BorderStyle.None
        };
        var frame = InputFrame(input, 10);
        frame.Bounds = new Rectangle(x, y + 26, fieldWidth, 36);
        parent.Controls.Add(frame);
        return input;
    }

    private static void StyleDropDown(ComboBox combo)
    {
        combo.DrawMode = DrawMode.OwnerDrawFixed;
        combo.ItemHeight = 30;
        combo.DrawItem += (_, e) =>
        {
            using var background = new SolidBrush((e.State & DrawItemState.Selected) != 0
                ? Theme.AccentDark : Theme.SurfaceAlt);
            e.Graphics.FillRectangle(background, e.Bounds);
            if (e.Index >= 0)
                TextRenderer.DrawText(e.Graphics, combo.Items[e.Index]?.ToString() ?? "",
                    combo.Font, new Rectangle(e.Bounds.X + 8, e.Bounds.Y, Math.Max(1, e.Bounds.Width - 14), e.Bounds.Height), Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
    }
}
