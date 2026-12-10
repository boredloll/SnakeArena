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

public sealed class MainForm : Form
{
    private readonly ISettingsStore _store = new JsonSettingsStore(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SnakeArena", "settings.json"));
    private readonly IMatchResultStore _results = new JsonMatchResultStore(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SnakeArena", "Results"));
    private MatchResult? _currentResult;
    private MatchResult? _selectedResult;
    private GameEngine? _savedEngine;
    private string _matchMode = "Локальный матч";
    private readonly HashSet<Guid> _seenNetworkResults = [];
    private readonly System.Windows.Forms.Timer _timer = new();
    private readonly Panel _content = new() { Dock = DockStyle.Fill, BackColor = Theme.Background };
    private readonly Label _topStatus = new();
    private readonly Dictionary<string, StyledButton> _navigation = [];
    private ArenaSettings _settings = new();
    private GameEngine? _engine;
    private ArenaBoard? _board;
    private Label? _tickLabel;
    private FlowLayoutPanel? _playersPanel;
    private string _section = "Главная";
    private bool _running;
    private RichTextBox? _trainingEditor;
    private Label? _trainingDiagnostics;
    private ScriptController? _trainingController;
    private readonly ScriptParser _scriptParser = new();
    private readonly ScriptStorage _scriptStorage = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnakeArena", "Scripts"));
    private const string CarefulChoice = "built:careful";
    private const string WallChoice = "built:wall";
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

    public MainForm()
    {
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
            Text = "◉  SNAKE ARENA", Dock = DockStyle.Top, Height = 62,
            ForeColor = Theme.Accent, Font = Theme.Font(16, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };
        sidebar.Controls.Add(brand);
        var menu = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, BackColor = Theme.Sidebar,
            Padding = new Padding(0, 22, 0, 0)
        };
        foreach (var name in new[] { "Главная", "Тренировка", "Пользовательская игра", "Новый турнир", "Симуляция", "Алгоритмы", "Результаты", "История" })
        {
            var button = new StyledButton(name) { Width = 184, Height = 46, TextAlign = ContentAlignment.MiddleLeft };
            button.Click += (_, _) => Navigate(name);
            _navigation[name] = button;
            menu.Controls.Add(button);
        }
        sidebar.Controls.Add(menu);
        menu.BringToFront();
        var footer = new Label
        {
            Text = "ЭТАП 1  •  ОСНОВА ПЛАТФОРМЫ", Dock = DockStyle.Bottom, Height = 36,
            ForeColor = Theme.Muted, Font = Theme.Font(8, FontStyle.Bold)
        };
        sidebar.Controls.Add(footer);
        return sidebar;
    }

    private Panel BuildTopbar()
    {
        var panel = new Panel { Dock = DockStyle.Top, Height = 70, BackColor = Theme.Background, Padding = new Padding(28, 14, 28, 8) };
        _topStatus.Dock = DockStyle.Right;
        _topStatus.Width = 250;
        _topStatus.TextAlign = ContentAlignment.MiddleRight;
        _topStatus.ForeColor = Theme.Muted;
        _topStatus.Font = Theme.Font(9);
        panel.Controls.Add(_topStatus);
        return panel;
    }

    private void Navigate(string section)
    {
        if (_section == "Пользовательская игра" && section != _section)
        {
            _onlineWatch?.Cancel();
            _onlineWatch = null;
        }
        _section = section;
        foreach (var pair in _navigation)
        {
            pair.Value.Selected = pair.Key == section;
            pair.Value.Invalidate();
        }
        _content.Controls.Clear();
        _board = null;
        _tickLabel = null;
        _playersPanel = null;
        var view = section switch
        {
            "Тренировка" => BuildTraining(),
            "Пользовательская игра" => BuildOnlineGame(),
            "Новый турнир" => BuildSetup(),
            "Симуляция" => BuildSimulation(),
            "Алгоритмы" => BuildAlgorithms(),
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
        var page = Page("Турниры алгоритмов", "Платформа для соревнования независимых стратегий управления змейками");
        var column = PageBody(page);
        var hero = new CardPanel { Height = 225, Dock = DockStyle.Top, BackColor = Theme.Surface };
        hero.Controls.Add(Label("КОД ВЫБИРАЕТ ПУТЬ", 25, FontStyle.Bold, Theme.Text, 45, 16, 700));
        hero.Controls.Add(Label("Создайте арену, запустите несколько алгоритмов и наблюдайте за матчем в реальном времени.",
            11, FontStyle.Regular, Theme.Muted, 87, 18, 750));
        var start = new StyledButton("Создать турнир", true) { Location = new Point(18, 140), Size = new Size(175, 46) };
        start.Click += (_, _) => Navigate("Новый турнир");
        hero.Controls.Add(start);
        var quick = new StyledButton("Быстрый запуск") { Location = new Point(204, 140), Size = new Size(175, 46) };
        quick.Click += (_, _) => StartNewMatch();
        hero.Controls.Add(quick);
        column.Controls.Add(hero);

        var stats = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 170, WrapContents = true, BackColor = Theme.Background };
        stats.Controls.Add(StatCard("УЧАСТНИКИ", _settings.ParticipantCount.ToString(), "одновременно на поле"));
        stats.Controls.Add(StatCard("ПОЛЕ", $"{_settings.Width} × {_settings.Height}", "клеток в текущем шаблоне"));
        stats.Controls.Add(StatCard("АЛГОРИТМЫ", (2 + _scriptStorage.ListNames().Count).ToString("00"), "встроенные и сохранённые"));
        column.Controls.Add(stats);

        var note = new CardPanel { Height = 128, Dock = DockStyle.Top };
        note.Controls.Add(Label("Фундамент проекта", 14, FontStyle.Bold, Theme.Text, 20, 16, 700));
        note.Controls.Add(Label("Создавайте скрипты в тренировке, назначайте их участникам и смотрите историю матчей. Турнирная серия — следующий этап.",
            10, FontStyle.Regular, Theme.Muted, 56, 16, 850));
        column.Controls.Add(note);
        return page;
    }

    private Control BuildTraining()
    {
        var page = Page("Тренировка", "Изучайте команды, проверяйте алгоритм и наблюдайте его выполнение");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(28, 0, 28, 24), BackColor = Theme.Background };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        ((TableLayoutPanel)page.Tag!).Controls.Add(layout, 0, 1);

        var editorCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(16) };
        var editorHeader = new Panel { Dock = DockStyle.Top, Height = 50, BackColor = Theme.Surface };
        editorHeader.Controls.Add(Label("АЛГОРИТМ", 10, FontStyle.Bold, Theme.Muted, 12, 12, 100));
        _trainingScriptNames = new ComboBox
        {
            Location = new Point(118, 14), Size = new Size(220, 30),
            DropDownStyle = ComboBoxStyle.DropDown, Text = _trainingName,
            BackColor = Theme.SurfaceAlt, ForeColor = Theme.Text, Font = Theme.Font(10)
        };
        _trainingScriptNames.Items.AddRange(_scriptStorage.ListNames().Cast<object>().ToArray());
        _trainingScriptNames.SelectedIndexChanged += (_, _) => SafeAction(() =>
        {
            if (_trainingScriptNames.SelectedItem is string name)
            {
                _trainingName = name;
                _trainingEditor!.Text = _scriptStorage.LoadNamed(name);
            }
        });
        editorHeader.Controls.Add(_trainingScriptNames);
        _trainingEditor = new RichTextBox
        {
            Text = _trainingDraft,
            BackColor = Color.FromArgb(16, 23, 37), ForeColor = Theme.Text,
            BorderStyle = BorderStyle.None, Font = new Font("Cascadia Mono", 11),
            AcceptsTab = true, WordWrap = false, ScrollBars = RichTextBoxScrollBars.Both,
            Location = new Point(16, 65), Size = new Size(380, 350)
        };
        editorCard.Controls.Add(_trainingEditor);
        editorCard.Resize += (_, _) => _trainingEditor.Bounds = new Rectangle(16, 65,
            Math.Max(100, editorCard.ClientSize.Width - 32), Math.Max(100, editorCard.ClientSize.Height - 160));
        _trainingEditor.TextChanged += (_, _) => _trainingDraft = _trainingEditor.Text;
        editorCard.Controls.Add(editorHeader);
        editorHeader.BringToFront();
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 42, BackColor = Theme.Surface };
        var check = new StyledButton("Проверить", true) { Width = 120, Height = 36 };
        check.Click += (_, _) => ValidateTraining();
        var save = new StyledButton("Сохранить", false) { Width = 120, Height = 36 };
        save.Click += (_, _) => SaveTraining();
        actions.Controls.Add(check);
        actions.Controls.Add(save);
        editorCard.Controls.Add(actions);
        _trainingDiagnostics = Label("Введите команды и нажмите «Проверить».", 9, FontStyle.Regular, Theme.Muted, 0, 0, 380);
        _trainingDiagnostics.Dock = DockStyle.Bottom;
        _trainingDiagnostics.Height = 34;
        editorCard.Controls.Add(_trainingDiagnostics);
        layout.Controls.Add(editorCard, 0, 0);

        var right = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, BackColor = Theme.Background };
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        var boardCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(8) };
        _board = new ArenaBoard();
        boardCard.Controls.Add(_board);
        right.Controls.Add(boardCard, 0, 0);
        var controls = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Theme.Background, Padding = new Padding(0, 10, 0, 0) };
        var run = new StyledButton("Запустить", true) { Width = 120, Height = 42 };
        run.Click += (_, _) => StartTraining();
        var pause = new StyledButton("Пауза") { Width = 100, Height = 42 };
        pause.Click += (_, _) => Pause();
        var step = new StyledButton("Шаг") { Width = 90, Height = 42 };
        step.Click += (_, _) => { Pause(); Advance(); };
        controls.Controls.AddRange([run, pause, step]);
        right.Controls.Add(controls, 0, 1);
        layout.Controls.Add(right, 1, 0);
        if (_engine is null || _trainingController is null) InitializeTrainingPreview();
        return page;
    }

    private Control BuildOnlineGame()
    {
        var page = Page("Пользовательская игра", "Создайте комнату или подключитесь к серверу по адресу");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            Padding = new Padding(28, 0, 28, 24), BackColor = Theme.Background };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
        ((TableLayoutPanel)page.Tag!).Controls.Add(layout, 0, 1);
        var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(18) };
        card.Controls.Add(Label("КОМНАТА", 11, FontStyle.Bold, Theme.Accent, 16, 18, 400));
        TextBox Field(string caption, string initial, int y)
        {
            card.Controls.Add(Label(caption, 9, FontStyle.Bold, Theme.Muted, y, 18, 400));
            var field = new TextBox { Text = initial, Location = new Point(18, y + 30), Size = new Size(340, 31),
                BackColor = Theme.SurfaceAlt, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Font(10) };
            card.Controls.Add(field);
            return field;
        }
        var address = Field("Адрес сервера", _onlineAddress, 55);
        var name = Field("Имя участника", "Участник", 130);
        var code = Field("Код комнаты (для подключения)", _onlineCode ?? "", 205);
        card.Controls.Add(Label("Алгоритм", 9, FontStyle.Bold, Theme.Muted, 280, 18, 100));
        var savedAlgorithms = new ComboBox
        {
            Location = new Point(120, 279), Size = new Size(238, 28),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Theme.SurfaceAlt, ForeColor = Theme.Text, Font = Theme.Font(9)
        };
        StyleDropDown(savedAlgorithms);
        savedAlgorithms.Items.AddRange(_scriptStorage.ListNames().Cast<object>().ToArray());
        card.Controls.Add(savedAlgorithms);
        var script = new RichTextBox { Text = "вперед(4)\nвправо", Location = new Point(18, 310), Size = new Size(340, 100),
            BackColor = Color.FromArgb(16, 23, 37), ForeColor = Theme.Text, BorderStyle = BorderStyle.None,
            Font = new Font("Cascadia Mono", 10) };
        card.Controls.Add(script);
        savedAlgorithms.SelectedIndexChanged += (_, _) => SafeAction(() =>
        {
            if (savedAlgorithms.SelectedItem is string selected)
                script.Text = _scriptStorage.LoadNamed(selected);
        });
        var create = new StyledButton("Создать", true) { Location = new Point(18, 425), Size = new Size(115, 42) };
        var join = new StyledButton("Войти") { Location = new Point(142, 425), Size = new Size(115, 42) };
        var ready = new StyledButton("Готов") { Location = new Point(266, 425), Size = new Size(115, 42) };
        var start = new StyledButton("Начать матч", true) { Location = new Point(18, 475), Size = new Size(170, 42) };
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
        _onlineStatus = Label("Запустите сервер и создайте комнату.", 10, FontStyle.Regular, Theme.Muted, 520, 18, 340);
        _onlineStatus.Height = 48;
        card.Controls.Add(_onlineStatus);
        _onlinePlayers = Label("", 10, FontStyle.Regular, Theme.Text, 560, 18, 340);
        _onlinePlayers.Height = 70;
        card.Controls.Add(_onlinePlayers);
        layout.Controls.Add(card, 0, 0);
        var board = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(8) };
        _board = new ArenaBoard();
        board.Controls.Add(_board);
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
                    if (!IsDisposed && IsHandleCreated) BeginInvoke(() => ShowOnlineUpdate(update));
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
        if (_section != "Пользовательская игра") return;
        if (_onlineStatus is not null)
            _onlineStatus.Text = update.Room.Finished ? $"Комната {update.Room.Code} · матч завершён" :
                update.Room.Started ? $"Комната {update.Room.Code} · тик {update.Room.Tick}" :
                $"Комната {update.Room.Code} · ожидание участников";
        if (_onlinePlayers is not null)
            _onlinePlayers.Text = string.Join(Environment.NewLine,
                update.Room.Participants.Select(p => $"{p.Name}: {(p.Ready ? "готов" : "ожидает")}"));
        if (update.Snapshot is not null) _board?.Show(update.Snapshot);
        if (update.Result is { } result && _seenNetworkResults.Add(result.Id))
        {
            SafeAction(() =>
            {
                _results.Save(result);
                _currentResult = result;
                _selectedResult = null;
                Navigate("Результаты");
            });
        }
    }

    private async Task OnlineAction(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Сетевая игра", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    private void InitializeTrainingPreview()
    {
        _settings.ParticipantCount = 1;
        var parse = _scriptParser.Parse(_trainingEditor?.Text ?? "вперед(1)");
        if (parse.Program is null) return;
        _trainingController = new ScriptController("Тренировочный скрипт", parse.Program);
        _engine = new GameEngine(_settings, [new Participant("Мой алгоритм", "#4FD8B0", _trainingController)]);
        _matchMode = "Тренировка";
        _currentResult = null;
        _savedEngine = null;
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

    private void SaveTraining()
    {
        SafeAction(() =>
        {
            var name = _trainingScriptNames?.Text.Trim() ?? _trainingName;
            _scriptStorage.Save(name, _trainingEditor?.Text ?? string.Empty);
            _trainingName = name;
            if (_trainingScriptNames is not null)
            {
                _trainingScriptNames.Items.Clear();
                _trainingScriptNames.Items.AddRange(_scriptStorage.ListNames().Cast<object>().ToArray());
                _trainingScriptNames.Text = name;
            }
            if (_trainingDiagnostics is not null) { _trainingDiagnostics.Text = "✓ Алгоритм сохранён в локальной библиотеке."; _trainingDiagnostics.ForeColor = Theme.Accent; }
        });
    }

    private void StartTraining()
    {
        SafeAction(() =>
        {
            var parse = _scriptParser.Parse(_trainingEditor?.Text ?? string.Empty);
            if (parse.Program is null) throw new InvalidOperationException(string.Join(Environment.NewLine, parse.Diagnostics));
            Pause();
            _settings.ParticipantCount = 1;
            _trainingController = new ScriptController("Тренировочный скрипт", parse.Program);
            _engine = new GameEngine(_settings, [new Participant("Мой алгоритм", "#4FD8B0", _trainingController)]);
            _matchMode = "Тренировка";
            _currentResult = null;
            _savedEngine = null;
            RefreshSimulation();
            Resume();
        });
    }

    private Control BuildSetup()
    {
        var page = Page("Новый турнир", "Настройте базовые параметры арены и запустите тестовый матч");
        var column = PageBody(page);
        var card = new CardPanel { Dock = DockStyle.Top, Height = 420 };
        card.Controls.Add(Label("Параметры матча", 16, FontStyle.Bold, Theme.Text, 20, 20, 500));
        card.Controls.Add(Label("Размеры и скорость можно менять перед каждым запуском.", 10,
            FontStyle.Regular, Theme.Muted, 54, 20, 600));

        var width = Input(card, "Ширина поля", _settings.Width, 16, 80, 108, 20);
        var height = Input(card, "Высота поля", _settings.Height, 12, 60, 108, 245);
        var players = Input(card, "Участники", _settings.ParticipantCount, 2, 4, 196, 20);
        var speed = Input(card, "Интервал тика (мс)", _settings.TickMilliseconds, 40, 1000, 196, 245);
        var maxTicks = Input(card, "Лимит тиков", _settings.MaxTicks, 50, 10000, 284, 20);
        var save = new StyledButton("Сохранить настройки") { Location = new Point(20, 354), Size = new Size(190, 44) };
        var run = new StyledButton("Запустить матч", true) { Location = new Point(220, 354), Size = new Size(190, 44) };
        void Apply()
        {
            _settings.Width = (int)width.Value;
            _settings.Height = (int)height.Value;
            _settings.ParticipantCount = (int)players.Value;
            _settings.TickMilliseconds = (int)speed.Value;
            _settings.MaxTicks = (int)maxTicks.Value;
            _settings.PlayerAlgorithms = [.. _playerChoices];
            _timer.Interval = _settings.TickMilliseconds;
            _store.Save(_settings);
        }
        save.Click += (_, _) => SafeAction(() => { Apply(); MessageBox.Show(this, "Настройки сохранены.", "Snake Arena"); });
        run.Click += (_, _) => SafeAction(() => { Apply(); StartNewMatch(); });
        card.Controls.Add(save);
        card.Controls.Add(run);
        column.Controls.Add(card);

        var algorithms = new CardPanel { Dock = DockStyle.Top, Height = 320 };
        algorithms.Controls.Add(Label("Алгоритмы участников", 15, FontStyle.Bold, Theme.Text, 18, 18, 600));
        algorithms.Controls.Add(Label("Выберите отдельную стратегию для каждой змейки.", 10,
            FontStyle.Regular, Theme.Muted, 52, 18, 700));
        for (int i = 0; i < 4; i++)
        {
            int playerIndex = i;
            int y = 96 + i * 53;
            algorithms.Controls.Add(Label($"Участник {i + 1}", 10, FontStyle.Bold, Theme.Text, y + 4, 18, 180));
            var choice = new ComboBox
            {
                Location = new Point(210, y), Size = new Size(310, 30),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Theme.SurfaceAlt, ForeColor = Theme.Text, Font = Theme.Font(10)
            };
            StyleDropDown(choice);
            choice.Items.AddRange(AvailableAlgorithms().Cast<object>().ToArray());
            choice.SelectedItem = choice.Items.Cast<AlgorithmChoice>().FirstOrDefault(x => x.Key == _playerChoices[i]);
            if (choice.SelectedIndex < 0) choice.SelectedIndex = i % 2 == 0 ? 0 : 1;
            choice.Enabled = i < players.Value;
            players.ValueChanged += (_, _) => choice.Enabled = playerIndex < players.Value;
            choice.SelectedIndexChanged += (_, _) =>
            {
                if (choice.SelectedItem is AlgorithmChoice selected) _playerChoices[playerIndex] = selected.Key;
            };
            algorithms.Controls.Add(choice);
        }
        column.Controls.Add(algorithms);

        var info = new CardPanel { Dock = DockStyle.Top, Height = 134 };
        info.Controls.Add(Label("Библиотека алгоритмов", 14, FontStyle.Bold, Theme.Text, 20, 16, 600));
        var description = Label("Сохраните скрипт в тренировке, затем выберите его для участника выше. Каждый участник получает собственный экземпляр алгоритма.",
            10, FontStyle.Regular, Theme.Muted, 57, 16, 880);
        description.Height = 60;
        info.Controls.Add(description);
        column.Controls.Add(info);
        return page;
    }

    private Control BuildSimulation()
    {
        var page = Page("Симуляция", "Наблюдайте за ходом матча и управляйте игровыми тиками");
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2,
            BackColor = Theme.Background, Padding = new Padding(28, 0, 28, 24)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 72));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        ((TableLayoutPanel)page.Tag!).Controls.Add(root, 0, 1);

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Theme.Background, Padding = new Padding(0, 10, 0, 6) };
        var start = new StyledButton("Старт", true) { Width = 90 };
        start.Click += (_, _) => { if (_engine is null || _engine.IsFinished) StartNewMatch(); else Resume(); };
        var pause = new StyledButton("Пауза") { Width = 90 };
        pause.Click += (_, _) => Pause();
        var step = new StyledButton("Шаг") { Width = 90 };
        step.Click += (_, _) => { Pause(); if (_engine is null) CreateMatch(); Advance(); };
        var restart = new StyledButton("Заново") { Width = 100 };
        restart.Click += (_, _) => StartNewMatch();
        var stop = new StyledButton("Стоп") { Width = 90 };
        stop.Click += (_, _) => { Pause(); _engine = null; Navigate("Симуляция"); };
        toolbar.Controls.AddRange([start, pause, step, restart, stop]);
        root.Controls.Add(toolbar, 0, 0);

        _tickLabel = Label("ТИК 0000", 11, FontStyle.Bold, Theme.Accent, 22, 0, 180);
        _tickLabel.Dock = DockStyle.Fill;
        _tickLabel.TextAlign = ContentAlignment.MiddleRight;
        root.Controls.Add(_tickLabel, 1, 0);

        var boardCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(8) };
        _board = new ArenaBoard();
        boardCard.Controls.Add(_board);
        root.Controls.Add(boardCard, 0, 1);
        var playerCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(14) };
        var playerHeader = Label("УЧАСТНИКИ", 10, FontStyle.Bold, Theme.Muted, 14, 12, 220);
        _playersPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, BackColor = Theme.Surface,
            Padding = new Padding(0, 44, 0, 0)
        };
        playerCard.Controls.Add(_playersPanel);
        playerCard.Controls.Add(playerHeader);
        playerHeader.BringToFront();
        root.Controls.Add(playerCard, 1, 1);

        if (_engine is null) CreateMatch();
        RefreshSimulation();
        return page;
    }

    private Control BuildAlgorithms()
    {
        var page = Page("Алгоритмы", "Независимые стратегии управления змейками");
        var column = PageBody(page);
        foreach (var (name, desc, color) in new[]
        {
            ("Осторожный", "Движется прямо, пока клетка свободна. Затем ищет поворот влево или вправо.", Theme.Accent),
            ("Обход стены", "Предпочитает правый поворот, а при блокировке продолжает прямо или поворачивает влево.", Theme.Gold)
        })
        {
            var card = new CardPanel { Dock = DockStyle.Top, Height = 125 };
            card.Controls.Add(Label("●  " + name, 15, FontStyle.Bold, color, 20, 16, 600));
            card.Controls.Add(Label(desc, 10, FontStyle.Regular, Theme.Muted, 58, 20, 850));
            column.Controls.Add(card);
        }
        foreach (var name in _scriptStorage.ListNames())
        {
            var saved = new CardPanel { Height = 95 };
            saved.Controls.Add(Label("●  " + name, 14, FontStyle.Bold, Theme.Accent, 14, 16, 550));
            saved.Controls.Add(Label("Сохранённый алгоритм • .snake", 9, FontStyle.Regular, Theme.Muted, 52, 18, 550));
            var edit = new StyledButton("Открыть в тренировке") { Size = new Size(190, 42) };
            saved.Resize += (_, _) => edit.Location = new Point(saved.ClientSize.Width - 210, 24);
            edit.Click += (_, _) => SafeAction(() =>
            {
                _trainingName = name;
                _trainingDraft = _scriptStorage.LoadNamed(name);
                Navigate("Тренировка");
            });
            saved.Controls.Add(edit);
            column.Controls.Add(saved);
        }
        return page;
    }

    private Control BuildResults()
    {
        var page = Page("Результаты матча", "Итоговая таблица и показатели участников");
        var column = PageBody(page);
        var selected = _selectedResult ?? _currentResult;
        if (selected is null)
        {
            var empty = new CardPanel { Dock = DockStyle.Top, Height = 175 };
            empty.Controls.Add(Label("Нет выбранного результата", 18, FontStyle.Bold, Theme.Text, 24, 22, 700));
            empty.Controls.Add(Label("Завершите матч или выберите запись в истории.",
                10, FontStyle.Regular, Theme.Muted, 69, 22, 700));
            var open = new StyledButton("Открыть историю", true) { Location = new Point(20, 110), Size = new Size(210, 42) };
            open.Click += (_, _) => Navigate("История");
            empty.Controls.Add(open);
            column.Controls.Add(empty);
            return page;
        }
        var winner = new CardPanel { Dock = DockStyle.Top, Height = 130 };
        winner.Controls.Add(Label("ПОБЕДИТЕЛЬ МАТЧА", 10, FontStyle.Bold, Theme.Gold, 18, 18, 500));
        winner.Controls.Add(Label(selected.Winner, 23, FontStyle.Bold, Theme.Text, 48, 18, 700));
        winner.Controls.Add(Label($"{selected.Mode}  •  {selected.FinishedAt.ToLocalTime():dd.MM.yyyy HH:mm}  •  {selected.Ticks} тиков",
            10, FontStyle.Regular, Theme.Muted, 94, 18, 700));
        column.Controls.Add(winner);
        foreach (var result in selected.Players)
        {
            var row = new CardPanel { Dock = DockStyle.Top, Height = 98 };
            row.Controls.Add(Label($"{result.Place:00}    {result.Name}", 13, FontStyle.Bold,
                ColorTranslator.FromHtml(result.ColorHex), 15, 16, 300));
            row.Controls.Add(Label($"{result.Score} очков  •  длина {result.Length}  •  {result.TicksSurvived} тиков  •  еда {result.FoodEaten}  •  бонусы {result.BonusesCollected}",
                10, FontStyle.Regular, Theme.Text, 43, 16, 850));
            row.Controls.Add(Label(result.EliminationReason, 9, FontStyle.Regular, Theme.Muted, 70, 16, 850));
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
                var row = new CardPanel { Height = 102 };
                row.Controls.Add(Label($"{match.FinishedAt.ToLocalTime():dd.MM.yyyy HH:mm}   •   {match.Mode}",
                    11, FontStyle.Bold, Theme.Text, 13, 16, 650));
                row.Controls.Add(Label($"Победитель: {match.Winner}   •   {match.Players.Count} участников   •   {match.Ticks} тиков",
                    10, FontStyle.Regular, Theme.Muted, 48, 16, 700));
                var open = new StyledButton("Открыть") { Size = new Size(130, 42) };
                row.Resize += (_, _) => open.Location = new Point(row.ClientSize.Width - 150, 28);
                open.Click += (_, _) => { _selectedResult = match; Navigate("Результаты"); };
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
        _matchMode = "Локальный матч";
        _currentResult = null;
        _selectedResult = null;
        _savedEngine = null;
        _trainingController = null;
        var colors = new[] { "#4FD8B0", "#F5A86C", "#8BA7FF", "#DE8CED" };
        var participants = Enumerable.Range(0, _settings.ParticipantCount)
            .Select(i => new Participant($"Алгоритм {i + 1}", colors[i],
                ControllerFor(_playerChoices[i])))
            .ToArray();
        _engine = new GameEngine(_settings, participants);
    }

    private IReadOnlyList<AlgorithmChoice> AvailableAlgorithms() =>
    [
        new(CarefulChoice, "Осторожный (встроенный)"),
        new(WallChoice, "Обход стены (встроенный)"),
        .. _scriptStorage.ListNames().Select(name => new AlgorithmChoice("script:" + name, name + " (.snake)"))
    ];

    private IAlgorithmController ControllerFor(string key)
    {
        if (key == CarefulChoice) return new CarefulController();
        if (key == WallChoice) return new WallFollowerController();
        if (!key.StartsWith("script:", StringComparison.Ordinal))
            throw new InvalidOperationException("Неизвестный алгоритм участника.");
        var name = key[7..];
        var parsed = _scriptParser.Parse(_scriptStorage.LoadNamed(name));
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
        if (_engine is null || _engine.IsFinished) return;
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
        if (_engine is null) return;
        SafeAction(() =>
        {
            _engine.Step();
            RefreshSimulation();
            if (_engine.IsFinished)
            {
                Pause();
                if (_savedEngine != _engine)
                {
                    _currentResult = MatchResult.FromSnapshot(_engine.Snapshot(), _matchMode);
                    _results.Save(_currentResult);
                    _savedEngine = _engine;
                }
                _selectedResult = null;
                Navigate("Результаты");
            }
        });
    }

    private void RefreshSimulation()
    {
        if (_engine is null) return;
        var snapshot = _engine.Snapshot();
        _board?.Show(snapshot);
        if (_tickLabel is not null) _tickLabel.Text = $"ТИК {snapshot.Tick:0000}";
        if (_playersPanel is not null)
        {
            _playersPanel.Controls.Clear();
            foreach (var snake in snapshot.Snakes)
            {
                var card = new Panel { BackColor = Theme.SurfaceAlt, Width = 220, Height = 94, Margin = new Padding(2, 2, 2, 10) };
                var name = Label("●  " + snake.Name, 11, FontStyle.Bold,
                    ColorTranslator.FromHtml(snake.ColorHex), 8, 11, 200);
                var score = Label($"{snake.Score} очков  •  длина {snake.Length}", 9,
                    FontStyle.Regular, Theme.Text, 36, 12, 200);
                var algorithm = Label(snake.IsActive ? snake.AlgorithmName : snake.EliminationReason, 9,
                    FontStyle.Regular, snake.IsActive ? Theme.Muted : Theme.Danger, 62, 12, 200);
                name.Height = score.Height = algorithm.Height = 24;
                card.Controls.Add(name);
                card.Controls.Add(score);
                card.Controls.Add(algorithm);
                _playersPanel.Controls.Add(card);
            }
        }
        UpdateStatus();
    }

    private void UpdateStatus() => _topStatus.Text = _running ? "●  МАТЧ ИДЁТ" :
        _engine?.IsFinished == true ? "●  МАТЧ ЗАВЕРШЁН" :
        _engine?.Tick > 0 ? "●  ПАУЗА" : "●  ГОТОВО К ЗАПУСКУ";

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
        var head = new Panel { Dock = DockStyle.Fill, Padding = new Padding(28, 0, 28, 0) };
        head.Controls.Add(Label(title, 22, FontStyle.Bold, Theme.Text, 0, 0, 900));
        head.Controls.Add(Label(subtitle, 10, FontStyle.Regular, Theme.Muted, 42, 1, 900));
        layout.Controls.Add(head, 0, 0);
        return page;
    }

    private static VerticalStackPanel PageBody(Panel page)
    {
        var body = new VerticalStackPanel();
        ((TableLayoutPanel)page.Tag!).Controls.Add(body, 0, 1);
        return body;
    }

    private static CardPanel StatCard(string title, string value, string caption)
    {
        var card = new CardPanel { Width = 250, Height = 145 };
        card.Controls.Add(Label(title, 9, FontStyle.Bold, Theme.Muted, 18, 14, 210));
        card.Controls.Add(Label(value, 23, FontStyle.Bold, Theme.Text, 48, 18, 210));
        card.Controls.Add(Label(caption, 9, FontStyle.Regular, Theme.Muted, 108, 18, 210));
        return card;
    }

    private static Label Label(string text, float size, FontStyle style, Color color, int y, int x, int width) => new()
    {
        Text = text, Font = Theme.Font(size, style), ForeColor = color,
        BackColor = Color.Transparent, AutoSize = false, Location = new Point(x, y),
        Size = new Size(width, 36)
    };

    private static NumericUpDown Input(Control parent, string caption, int value, int minimum, int maximum, int y, int x)
    {
        parent.Controls.Add(Label(caption, 10, FontStyle.Bold, Theme.Muted, y, x, 210));
        var input = new NumericUpDown
        {
            Minimum = minimum, Maximum = maximum, Value = Math.Clamp(value, minimum, maximum),
            Location = new Point(x, y + 34), Size = new Size(200, 36),
            Font = Theme.Font(13, FontStyle.Bold), BackColor = Theme.SurfaceAlt,
            ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle
        };
        parent.Controls.Add(input);
        return input;
    }

    private static void StyleDropDown(ComboBox combo)
    {
        combo.DrawMode = DrawMode.OwnerDrawFixed;
        combo.ItemHeight = 24;
        combo.DrawItem += (_, e) =>
        {
            using var background = new SolidBrush((e.State & DrawItemState.Selected) != 0
                ? Theme.AccentDark : Theme.SurfaceAlt);
            e.Graphics.FillRectangle(background, e.Bounds);
            if (e.Index >= 0)
                TextRenderer.DrawText(e.Graphics, combo.Items[e.Index]?.ToString() ?? "",
                    combo.Font, e.Bounds, Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
    }
}
