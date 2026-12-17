using SnakeArena.Core.Algorithms;
using SnakeArena.Core.Game;
using SnakeArena.Core.Models;
using SnakeArena.Core.Storage;
using SnakeArena.Core.Scripting;
using SnakeArena.Core.Statistics;
using SnakeArena.Network.Client;
using SnakeArena.WinForms.UI.Controls;

namespace SnakeArena.WinForms.UI;

public sealed partial class MainForm : Form
{
    private readonly ISettingsStore _store;
    private readonly IMatchResultStore _results;
    private int _skippedResults;
    private MatchResult? _currentResult;
    private MatchResult? _matchSummary;
    private MatchResult? _practiceSummary;
    private MatchResult? _selectedResult;
    private GameEngine? _match;
    private GameEngine? _practice;
    private string? _practiceSource;
    private ScriptController? _practiceController;
    private GameEngine? ActiveEngine => _section switch
    {
        "Тренировка" => _practice,
        "Симуляция" => _match,
        _ => null
    };
    private readonly FlowLayoutPanel _tabs = new() { Dock = DockStyle.Fill, WrapContents = false };
    private static readonly string[] TournamentTabs = ["Новый турнир", "Симуляция", "Результаты", "История"];
    private readonly System.Windows.Forms.Timer _timer = new();
    private readonly Panel _content = new() { Dock = DockStyle.Fill, BackColor = Theme.Background };
    private readonly Panel _topBar = new();
    private readonly Dictionary<string, StyledButton> _navigation = [];
    private ArenaSettings _settings = new();
    private ArenaSettings? _setupDraft;
    private ArenaBoard? _board;
    private RoundProgress? _progress;
    private Label? _playerHeader;
    private TableLayoutPanel? _playersPanel;
    private string _section = "Главная";
    private bool _running;
    private RichTextBox? _trainingEditor;
    private Label? _trainingDiagnostics;
    private StyledButton? _playButton;
    private StyledButton? _pauseButton;
    private readonly ScriptParser _scriptParser = new();
    private readonly ScriptStorage _scriptStorage;
    private readonly ScriptStorage _overrides;
    private const string CarefulChoice = BuiltInScript.Careful;
    private const string WallChoice = BuiltInScript.Wall;
    private readonly string[] _playerChoices = [CarefulChoice, WallChoice, CarefulChoice, WallChoice];
    private ComboBox? _trainingScriptNames;
    private string _trainingName = "Мой алгоритм";
    private string _trainingDraft = "# Соберите простой маршрут\nвперед(6)\nвправо\nповторить(3)\n    вперед(4)\n    влево\nконец";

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
        _results = new JsonMatchResultStore(Path.Combine(dataDirectory, "Results"), _ => _skippedResults++);
        _overrides = new ScriptStorage(Path.Combine(dataDirectory, "BuiltIn"));
        _scriptStorage = new ScriptStorage(Path.Combine(dataDirectory, "Scripts"));
        Text = "Snake Arena — турниры алгоритмов";
        using var iconStream = typeof(MainForm).Assembly.GetManifestResourceStream("Snake.ico")!;
        var windowIcon = new Icon(iconStream, 32, 32);
        Icon = windowIcon;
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
        // Выбор в форме турнира остаётся черновиком до сохранения или запуска.
        _settings.PlayerAlgorithms = [.. _playerChoices];
        if (_settings.ParticipantCount < 2) _settings.ParticipantCount = 2;
        if (_settings.Error != null) _settings = new ArenaSettings { PlayerAlgorithms = [.. _playerChoices] };
        _timer.Interval = _settings.TickMilliseconds;
        _timer.Tick += (_, _) => Advance();
        Disposed += (_, _) =>
        {
            _timer.Dispose();
            windowIcon.Dispose();
            _session?.Dispose();
            _session = null;
        };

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
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 196, BackColor = Theme.Sidebar, Padding = new Padding(14, 14, 14, 16) };
        var brand = Label("Snake Arena", 16, FontStyle.Bold, Theme.Text, 0, 0, 168);
        brand.Dock = DockStyle.Top;
        brand.Height = 54;
        brand.Padding = new Padding(18, 0, 0, 0);
        sidebar.Controls.Add(brand);
        var menu = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, BackColor = Theme.Sidebar,
            Padding = new Padding(0, 8, 0, 0)
        };
        foreach (var name in new[] { "Главная", "Тренировка", "Турнир", "Сетевая игра", "Алгоритмы" })
        {
            var button = new StyledButton(name) { Width = 160, Height = 48, TextAlign = ContentAlignment.MiddleLeft };
            button.Click += (_, _) =>
            {
                string target = name switch
                {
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
        var footer = new StyledButton("История матчей") { Dock = DockStyle.Bottom, Height = 46, TextAlign = ContentAlignment.MiddleLeft };
        _navigation["История"] = footer;
        footer.Click += (_, _) => Navigate("История");
        sidebar.Controls.Add(footer);
        menu.BringToFront();
        sidebar.Paint += (_, e) =>
        {
            using var divider = new Pen(Theme.Border);
            e.Graphics.DrawLine(divider, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
        };
        return sidebar;
    }

    private Panel BuildTopbar()
    {
        var panel = _topBar;
        panel.Dock = DockStyle.Top;
        panel.BackColor = Theme.Background;
        panel.Padding = new Padding(28, 0, 28, 0);
        panel.Controls.Add(_tabs);
        return panel;
    }

    private void Navigate(string section, MatchResult? result = null)
    {
        if (_running) Pause();
        if (section == "Результаты") _selectedResult = result;
        _section = section;
        _timeline = null;
        string[] tabs = section == "Повтор" || TournamentTabs.Contains(section) ? TournamentTabs : [];
        string parent = tabs.Length > 0 ? "Турнир" : section == "Редактор алгоритма" ? "Алгоритмы" : section;
        _topBar.Height = tabs.Length == 0 ? 26 : 74;
        _tabs.Visible = tabs.Length > 0;
        _tabs.SuspendLayout();
        while (_tabs.Controls.Count > 0) _tabs.Controls[0].Dispose();
        foreach (string tab in tabs)
        {
            var button = new StyledButton(tab)
            {
                IsTab = true, Width = 135, Height = 40, Margin = new Padding(0, 14, 8, 0),
                Selected = tab == section || (section == "Повтор" && tab == "Результаты")
            };
            button.Click += (_, _) => { if (tab != _section) Navigate(tab); };
            _tabs.Controls.Add(button);
        }
        _tabs.ResumeLayout();
        foreach (var pair in _navigation)
        {
            pair.Value.Selected = pair.Key == (section == "История" ? section : parent);
        }
        while (_content.Controls.Count > 0) _content.Controls[0].Dispose();
        _board = null;
        _progress = null;
        _playerHeader = null;
        _stepButton = null;
        _playersPanel = null;
        _playButton = _pauseButton = null;
        _trainingEditor = null;
        _trainingScriptNames = null;
        _trainingDiagnostics = null;
        var view = section switch
        {
            "Тренировка" => BuildTraining(),
            "Сетевая игра" => BuildOnlineGame(),
            "Новый турнир" => BuildSetup(),
            "Симуляция" => BuildSimulation(),
            "Алгоритмы" => BuildAlgorithms(),
            "Редактор алгоритма" => BuildAlgorithmEditor(),
            "Результаты" => BuildResults(),
            "Повтор" when _lastReplay != null => BuildReplay(_lastReplay),
            "История" => BuildHistory(),
            _ => BuildHome()
        };
        view.Dock = DockStyle.Fill;
        _content.Controls.Add(view);
        UpdatePlayback();
    }

    private Control BuildHome()
    {
        var root = new TableLayoutPanel
        {
            ColumnCount = 2, RowCount = 2, Padding = new Padding(28, 0, 28, 28),
            Margin = Padding.Empty, BackColor = Theme.Background
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 202));
        var hero = new Arcade { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 20) };
        var title = Label("Локальный матч", 25, FontStyle.Bold, Theme.Text, 0, 36, 355);
        title.Height = 54;
        var settings = Label($"Поле {_settings.Width} × {_settings.Height}    ·    Участников {_settings.ParticipantCount}    ·    Лимит {_settings.MaxTicks}",
            10, FontStyle.Regular, Theme.Muted, 0, 36, 380);
        bool paused = _match is { IsFinished: false, Tick: > 0 };
        var start = new StyledButton(paused ? "Продолжить" : "Быстрый старт", true) { Size = new Size(158, 44) };
        start.Click += (_, _) =>
        {
            if (!paused) StartNewMatch();
            else { Navigate("Симуляция"); Resume(); }
        };
        var setup = new StyledButton(paused ? "Быстрый старт" : "Настроить") { Size = new Size(148, 44) };
        setup.Click += (_, _) => { if (paused) StartNewMatch(); else Navigate("Новый турнир"); };
        if (paused)
        {
            title.Text = "Текущий матч";
            settings.Text = $"Ход {_match!.Tick} из {_match.MaxTicks}";
        }
        hero.Resize += (_, _) =>
        {
            int y = Math.Max(12, (hero.Height - 165) / 2);
            title.Top = y;
            settings.Top = y + 60;
            start.Location = new Point(36, y + 117);
            setup.Location = new Point(start.Right + 12, start.Top);
        };
        hero.Controls.AddRange([title, settings, start, setup]);
        root.Controls.Add(hero, 0, 0);
        root.SetColumnSpan(hero, 2);

        void AddCard(int index, string heading, string details, string caption, Action open)
        {
            var card = new CardPanel { Dock = DockStyle.Fill, Margin = index == 0 ? new Padding(0, 0, 10, 0) : new Padding(10, 0, 0, 0) };
            var header = Label(heading, 15, FontStyle.Bold, Theme.Text, 24, 26, 320);
            var description = Label(details, 10, FontStyle.Regular, Theme.Muted, 64, 26, 320);
            description.Height = 48;
            var button = new StyledButton(caption) { Bounds = new Rectangle(26, 132, 156, 42) };
            button.Click += (_, _) => open();
            card.Resize += (_, _) => header.Width = description.Width = Math.Max(1, card.Width - 52);
            card.Controls.AddRange([header, description, button]);
            root.Controls.Add(card, index, 1);
        }

        AddCard(0, "Алгоритмы", $"Встроенных стратегий {BuiltInScript.All.Count}    ·    Своих {_scriptStorage.ListNames().Count}",
            "Библиотека", () => Navigate("Алгоритмы"));
        var last = _currentResult;
        if (last == null)
        {
            try { last = _currentResult = _results.List().FirstOrDefault(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { System.Diagnostics.Trace.TraceWarning("История недоступна: {0}", ex.Message); }
        }
        if (last != null)
            AddCard(1, "Последний матч", $"{last.Mode}    ·    {last.Winner}    ·    Ходов {last.Ticks}",
                "К результату", () => Navigate("Результаты", last));
        else
            AddCard(1, "Тренировка", "Пошаговая проверка стратегии", "Открыть редактор", () => Navigate("Тренировка"));
        return root;
    }

    private static readonly double[] PlaybackRates = [1, 2, 4, .5];
    private readonly int[] _rates = [0, 0];
    private StyledButton? _stepButton;

    private int RateIndex => _section == "Тренировка" ? 0 : 1;
    private double CurrentRate => PlaybackRates[_rates[RateIndex]];
    private int PlaybackInterval => (int)Math.Round(_settings.TickMilliseconds / CurrentRate);

    private CardPanel CreateBoardCard()
    {
        var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(8), Margin = Padding.Empty };
        _board = new ArenaBoard();
        var legend = new BoardLegend();
        var rate = new StyledButton($"Скорость  ×{CurrentRate:0.#}")
        {
            Dock = DockStyle.Right, Width = 138, AccessibleDescription = "Изменить скорость воспроизведения"
        };
        rate.Click += (_, _) =>
        {
            _rates[RateIndex] = (_rates[RateIndex] + 1) % PlaybackRates.Length;
            rate.Text = $"Скорость  ×{CurrentRate:0.#}";
            _timer.Interval = PlaybackInterval;
        };
        legend.Controls.Add(rate);
        card.Controls.AddRange([_board, legend]);
        return card;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_timeline?.SeekByKey(keyData) == true) return true;
        if (keyData == Keys.F5 && _playButton != null)
        {
            (_running ? _pauseButton : _playButton)?.PerformClick();
            return true;
        }
        if (keyData == Keys.F10 && _stepButton != null)
        {
            _stepButton.PerformClick();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private Control BuildTraining()
    {
        var page = Page("Тренировка");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = Padding.Empty, Padding = new Padding(28, 0, 28, 24), BackColor = Theme.Background };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        ((TableLayoutPanel)page.Tag!).Controls.Add(layout, 0, 1);

        var editorCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(16) };
        var editorHeader = new Panel { Dock = DockStyle.Top, Height = 50, BackColor = Theme.Surface };
        editorHeader.Controls.Add(Label("Алгоритм", 10, FontStyle.Bold, Theme.Muted, 12, 0, 100));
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
            BackColor = Theme.Ink, ForeColor = Theme.Text,
            Font = new Font("Cascadia Mono", 11)
        };
        var editor = InputFrame(_trainingEditor, 12);
        editor.Dock = DockStyle.Fill;
        editorCard.Controls.Add(editor);
        _trainingEditor.TextChanged += (_, _) =>
        {
            _trainingDraft = _trainingEditor.Text;
            _practice = null;
            _practiceSummary = null;
            Pause();
            _board?.ResetPreview();
            if (_trainingDiagnostics is not null)
            {
                _trainingDiagnostics.ForeColor = Theme.Muted;
                _trainingDiagnostics.Text = "";
            }
        };
        editorCard.Controls.Add(editorHeader);

        var check = new StyledButton("Проверить") { Width = 120, Height = 36 };
        check.Click += (_, _) => ValidateTraining();
        var save = new StyledButton("Сохранить", false) { Width = 120, Height = 36 };
        save.Click += (_, _) => SaveTraining();

        _trainingDiagnostics = Label("", 9, FontStyle.Regular, Theme.Muted, 0, 0, 380);
        _trainingDiagnostics.Dock = DockStyle.Bottom;
        _trainingDiagnostics.Height = 42;
        _trainingDiagnostics.Visible = false;
        _trainingDiagnostics.TextChanged += (sender, _) =>
        {
            if (sender is Label label) label.Visible = label.Text.Length > 0;
        };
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

        layout.Controls.Add(CreateBoardCard(), 1, 0);
        var (run, pause) = PlaybackButtons(StartTraining);
        var step = new StyledButton("Шаг") { AccessibleDescription = "Один ход (F10)", Width = 90, Height = 42 };
        _stepButton = step;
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

    private void ShowFinish(MatchResult result)
    {
        _board?.Finish(result, () => Navigate("Результаты", result));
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
        var title = string.IsNullOrWhiteSpace(_trainingName) ? "Мой алгоритм" : _trainingName.Trim();
        var controller = new ScriptController(title, parse.Program);
        _practiceController = controller;
        _practice = new GameEngine(settings, [new Participant(title, "#4FD8B0", controller)]);
        _practiceFrames.Start(_practice);
        _practiceSource = _trainingDraft;
        RefreshSimulation();
    }

    private void ValidateTraining()
    {
        var parse = _scriptParser.Parse(_trainingEditor?.Text ?? string.Empty);
        if (_trainingDiagnostics is null) return;
        bool invalid = parse.Program is null;
        _trainingDiagnostics.Text = !invalid
            ? "Ошибок нет."
            : parse.Diagnostics[0].ToString();
        _trainingDiagnostics.ForeColor = invalid ? Theme.Danger : Theme.Accent;
        if (invalid && _trainingEditor is { } editor)
            SelectDiagnostic(editor, parse.Diagnostics[0]);
        UpdatePlayback();
    }

    private static void SelectDiagnostic(RichTextBox editor, ScriptDiagnostic diagnostic)
    {
        if (editor is ScriptEditor script) script.MarkLine(diagnostic.Line, error: true);
        int line = diagnostic.Line - 1;
        editor.Select(Math.Max(0, editor.GetFirstCharIndexFromLine(line)), editor.Lines.ElementAtOrDefault(line)?.Length ?? 0);
        editor.Focus();
        editor.ScrollToCaret();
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
            if (_trainingDiagnostics is not null) { _trainingDiagnostics.Text = "Алгоритм сохранён."; _trainingDiagnostics.ForeColor = Theme.Accent; }
        });
    }

    private void StartTraining()
    {
        SafeAction(() =>
        {
            if (_running) return;
            bool restart = _practice is null || _practice.IsFinished || _practiceSource != _trainingDraft;
            Pause();
            if (restart) InitializeTrainingPreview();
            Resume();
        });
    }

    private Control BuildSetup()
    {
        var page = Page("Новый турнир");
        var column = PageBody(page);
        var settings = new TableLayoutPanel { Height = 396, ColumnCount = 2, RowCount = 1 };
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 477));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0,0,12,0) };
        card.Controls.Add(Label("Параметры матча", 15, FontStyle.Bold, Theme.Text, 20, 20, 425));

        var draft = _setupDraft ??= _settings.Copy();
        var width = Input(card, "Ширина поля", draft.Width, 16, 80, 62, 20);
        var height = Input(card, "Высота поля", draft.Height, 12, 60, 62, 245);
        var players = Input(card, "Количество участников", draft.ParticipantCount, 2, 4, 138, 20, 425);

        var toggle = new StyledButton("Скорость и лимит") { Bounds = new Rectangle(20, 218, 425, 42) };
        var advanced = new Panel { Bounds = new Rectangle(20, 272, 425, 64), Visible = false };
        var speed = Input(advanced, "Интервал тика (мс)", draft.TickMilliseconds, 40, 1000, 0, 0);
        var maxTicks = Input(advanced, "Лимит тиков", draft.MaxTicks, 50, 10000, 0, 225);
        var reset = new StyledButton("По умолчанию") { Bounds = new Rectangle(290, 218, 155, 42), Visible = false };
        reset.Click += (_, _) =>
        {
            var defaults = new ArenaSettings();
            speed.Value = defaults.TickMilliseconds;
            maxTicks.Value = defaults.MaxTicks;
        };
        card.Controls.AddRange([toggle, reset, advanced]);
        var save = new StyledButton("Сохранить") { Size = new Size(200, 44) };
        var run = new StyledButton("Запустить матч", true) { Size = new Size(200, 44) };
        void ReadInputs()
        {
            save.Text = "Сохранить";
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
            if (_settings.Width != draft.Width || _settings.Height != draft.Height || _settings.MaxTicks != draft.MaxTicks)
                _practice = null;
            _settings = draft.Copy();
            _timer.Interval = _settings.TickMilliseconds;
            InvalidateMatchPreview();
        }
        save.Click += (_, _) => SafeAction(() => { Apply(); save.Text = "Сохранено"; });
        run.Click += (_, _) => SafeAction(() => { Apply(); StartNewMatch(); });
        card.Controls.Add(save);
        card.Controls.Add(run);
        settings.Controls.Add(card);
        column.Controls.Add(settings);

        var algorithms = new CardPanel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        algorithms.Controls.Add(Label("Алгоритмы участников", 15, FontStyle.Bold, Theme.Text, 20, 20, 270));
        var rows = new List<Panel>();
        var available = AvailableAlgorithms();
        for (int i = 0; i < 4; i++)
        {
            int playerIndex = i;
            var row = new Panel { Location = new Point(20, 62 + i * 76), Height = 64 };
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
                save.Text = "Сохранить";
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
            toggle.Text = expanded ? "Скрыть параметры" : "Скорость и лимит";
            toggle.Width = expanded ? 258 : 425;
            advanced.Visible = reset.Visible = expanded;
            settings.Height = expanded ? 416 : players.Value == 4 ? 374 : 344;
            save.Location = new Point(20, settings.Height - 64);
            run.Location = new Point(245, settings.Height - 64);
        }
        players.ValueChanged += (_, _) => UpdateLayout();
        toggle.Click += (_, _) => { expanded = !expanded; UpdateLayout(); };
        UpdateLayout();

        return page;
    }

    private Control BuildSimulation()
    {
        var page = Page("Симуляция");
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2,
            BackColor = Theme.Background, Margin = Padding.Empty, Padding = new Padding(28, 0, 28, 24)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 290));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        ((TableLayoutPanel)page.Tag!).Controls.Add(root, 0, 1);

        var (start, pause) = PlaybackButtons(() =>
        {
            if (ActiveEngine is null || ActiveEngine.IsFinished) StartNewMatch();
            else Resume();
        });
        var step = new StyledButton("Шаг") { AccessibleDescription = "Один ход (F10)", Width = 90 };
        _stepButton = step;
        step.Click += (_, _) => SafeAction(() => { Pause(); if (_match is null || _match.IsFinished) CreateMatch(); Advance(); });
        var restart = new StyledButton("Заново");
        restart.Click += (_, _) => StartNewMatch();
        var stop = new StyledButton("Стоп");
        stop.Click += (_, _) => { Pause(); _match = null; Navigate("Симуляция"); };
        var toolbar = ButtonRow(start, pause, step, restart, stop);
        toolbar.ColumnStyles[0].Width = 24;
        for (int i = 1; i < toolbar.ColumnCount; i++) toolbar.ColumnStyles[i].Width = 19;
        toolbar.Margin = new Padding(0, 4, 12, 14);
        toolbar.Padding = new Padding(0, 6, 0, 0);
        root.Controls.Add(toolbar, 0, 0);

        _progress = new RoundProgress();
        root.Controls.Add(_progress, 1, 0);

        var boardCard = CreateBoardCard();
        boardCard.Margin = new Padding(0, 0, 12, 0);
        root.Controls.Add(boardCard, 0, 1);
        root.Controls.Add(CreateRoster(), 1, 1);
        if (_match is null) SafeAction(CreateMatch);
        RefreshSimulation();
        return page;
    }

    private CardPanel CreateRoster()
    {
        var playerCard = new CardPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(12) };
        _playerHeader = Label("", 10, FontStyle.Bold, Theme.Muted, 0, 0, 220);
        _playerHeader.Dock = DockStyle.Top;
        _playerHeader.Height = 30;
        _playersPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, BackColor = Theme.Surface };
        _playersPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        playerCard.Controls.AddRange([_playersPanel, _playerHeader]);
        return playerCard;
    }

    private Control BuildResults()
    {
        var page = Page("Результаты матча");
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
        bool solo = selected.Players.Count == 1;
        bool tie = !solo && selected.Players[1].Place == 1;
        var accent = solo ? Theme.Accent : tie ? Theme.Violet : Theme.Gold;
        var winner = new CardPanel { Height = 126, BackColor = Theme.Mix(Theme.Surface, accent, .045f) };
        string caption = solo ? "ИТОГ ТРЕНИРОВКИ" : tie ? "ИТОГ МАТЧА" : "ПОБЕДИТЕЛЬ";
        winner.Controls.Add(Label(caption, 9, FontStyle.Bold, accent, 15, 22, 340));
        var headline = Label(solo ? selected.Players[0].EliminationReason : selected.Winner, 18, FontStyle.Bold, Theme.Text, 42, 22, 450);
        string mode = selected.RoomCode is null ? selected.Mode : $"Комната {selected.RoomCode}";
        var summary = Label($"{mode}  •  {selected.FinishedAt.ToLocalTime():dd.MM.yy HH:mm}  •  Поле {selected.Width} × {selected.Height}  •  Тиков {selected.Ticks}",
            10, FontStyle.Regular, Theme.Muted, 82, 22, 450);
        var replay = new StyledButton("Повтор", true) { Size = new Size(148, 44) };
        bool recorded = _lastReplay?.Result.Id == selected.Id;
        replay.Visible = recorded;
        replay.Click += (_, _) => Navigate("Повтор");
        winner.Resize += (_, _) =>
        {
            replay.Location = new Point(winner.Width - 170, 41);
            headline.Width = summary.Width = Math.Max(1, (recorded ? replay.Left : winner.Width) - 40);
        };
        winner.Controls.AddRange([headline, summary, replay]);
        column.Controls.Add(winner);
        foreach (var result in selected.Players)
        {
            var row = new CardPanel { Height = 82 };
            Color color = ColorTranslator.FromHtml(result.ColorHex);
            string title = result.Name;
            if (selected.RoomCode is not null) title += $"    ·    {result.AlgorithmName}";
            var name = Label(title, 12, FontStyle.Bold, color, 14, 22, 260);
            string detail = solo ? (result.Survived ? "Достигнут лимит тиков" : $"Выбыла на ходу {selected.Ticks}")
                : $"{result.Place} место    •    {result.EliminationReason}";
            var reason = Label(detail, 9, FontStyle.Regular, Theme.Muted, 39, 22, 260);
            reason.Height = 36;
            row.Controls.AddRange([name, reason]);
            var stats = new TableLayoutPanel { ColumnCount = 5, RowCount = 2, Height = 58 };
            stats.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
            stats.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            void Stat(string label, int value)
            {
                int i = stats.ColumnStyles.Count;
                stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
                var caption = Label(label, 9, FontStyle.Regular, Theme.Muted, 0, 0, 70);
                var number = Label(value.ToString(), 13, FontStyle.Bold, Theme.Text, 0, 0, 70);
                caption.Dock = number.Dock = DockStyle.Fill;
                caption.Margin = number.Margin = Padding.Empty;
                caption.TextAlign = number.TextAlign = ContentAlignment.MiddleCenter;
                stats.Controls.Add(number, i, 0);
                stats.Controls.Add(caption, i, 1);
            }
            Stat("Очки", result.Score);
            Stat("Длина", result.Length);
            Stat("Ходы", result.TicksSurvived);
            Stat("Еда", result.FoodEaten);
            Stat("Бонусы", result.BonusesCollected);
            row.Controls.Add(stats);
            row.Resize += (_, _) =>
            {
                int w = Math.Clamp(row.Width / 2, 370, 560);
                stats.SetBounds(row.Width - w - 12, 14, w, 56);
                name.Width = reason.Width = Math.Max(1, stats.Left - 36);
            };
            column.Controls.Add(row);
        }
        var history = new StyledButton("Все матчи") { Width = 156, Height = 40 };
        history.Click += (_, _) => Navigate("История");
        var actions = new Panel { Height = 42 };
        actions.Controls.Add(history);
        column.Controls.Add(actions);
        return page;
    }

    private Control BuildHistory()
    {
        var page = Page("История матчей");
        var column = PageBody(page);
        var sync = new StyledButton("Загрузить с сервера") { Width = 196, Height = 40, Dock = DockStyle.Right };
        sync.Click += async (_, _) => await OnlineAction(async () =>
        {
            using var client = new ArenaClient(_onlineAddress);
            foreach (var match in await client.ListResultsAsync()) _results.Save(match);
            if (!sync.IsDisposed) Navigate("История");
        });
        var toolbar = new Panel { Height = 40 };
        var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        toolbar.Controls.AddRange([filters, sync]);
        column.Controls.Add(toolbar);
        try
        {
            _skippedResults = 0;
            var matches = _results.List();
            if (_skippedResults > 0)
                column.Controls.Add(Label($"Пропущено файлов с ошибками чтения — {_skippedResults}. Они оставлены на диске.",
                    10, FontStyle.Regular, Theme.Gold, 0, 0, 700));
            if (matches.Count == 0)
            {
                var empty = new CardPanel { Height = 120 };
                empty.Controls.Add(Label("Пока нет завершённых матчей.", 14, FontStyle.Bold, Theme.Muted, 20, 18, 700));
                column.Controls.Add(empty);
            }
            var records = new List<(Control Row, string Mode)>();
            foreach (var match in matches)
            {
                var row = new CardPanel { Height = 96 };
                var color = match.RoomCode != null ? Theme.Sky : match.Players.Count == 1 ? Theme.Accent : Theme.Gold;
                row.Controls.Add(Label($"{match.Mode}    •    {match.FinishedAt.ToLocalTime():dd.MM.yyyy HH:mm}",
                    11, FontStyle.Bold, color, 16, 22, 650));
                string summary = match.Players.Count == 1 ? $"{match.Players[0].Name}   •   {match.Players[0].EliminationReason}" :
                    $"{match.Winner}   •   Участников {match.Players.Count}";
                row.Controls.Add(Label($"{summary}   •   Тиков {match.Ticks}",
                    10, FontStyle.Regular, Theme.Muted, 50, 22, 700));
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
                records.Add((row, match.RoomCode != null ? "По сети" : match.Players.Count == 1 ? "Тренировка" : "Турнир"));
            }
            foreach (var mode in new[] { "Все", "Турнир", "Тренировка", "По сети" })
            {
                int count = records.Count(r => mode == "Все" || r.Mode == mode);
                var filter = new StyledButton($"{mode}  {count}") { Height = 40, Width = mode == "Тренировка" ? 144 : 106,
                    Margin = new Padding(0, 0, 8, 0), Selected = mode == "Все", Enabled = count > 0 };
                filter.Click += (_, _) =>
                {
                    foreach (StyledButton button in filters.Controls)
                    {
                        button.Selected = button == filter;
                    }
                    column.SuspendLayout();
                    foreach (var record in records) record.Row.Visible = mode == "Все" || mode == record.Mode;
                    column.ResumeLayout(true);
                };
                filters.Controls.Add(filter);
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
        _selectedResult = null;
        var colors = new[] { "#4FD8B0", "#F5A86C", "#8BA7FF", "#DE8CED" };
        var participants = Enumerable.Range(0, _settings.ParticipantCount)
            .Select(i =>
            {
                var controller = ControllerFor(_settings.PlayerAlgorithms[i]);
                return new Participant($"{i + 1} · {controller.Name}", colors[i], controller);
            })
            .ToArray();
        _match = new GameEngine(_settings, participants);
        _matchFrames.Start(_match);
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
            CreateMatch();
            Navigate("Симуляция");
            Resume();
        });
    }

    private void Resume()
    {
        if (ActiveEngine is null || ActiveEngine.IsFinished) return;
        _timer.Interval = PlaybackInterval;
        _running = true;
        _timer.Start();
        UpdatePlayback();
    }

    private void Pause()
    {
        _timer.Stop();
        _running = false;
        UpdatePlayback();
    }

    private void Advance()
    {
        if (ActiveEngine is null || ActiveEngine.IsFinished) return;
        SafeAction(() =>
        {
            var snapshot = ActiveEngine.Step();
            bool training = _section == "Тренировка";
            var recording = training ? _practiceFrames : _matchFrames;
            recording.Append(snapshot, training ? _practiceController?.CurrentLine ?? 0 : 0);
            RefreshSimulation(snapshot);
            if (snapshot.IsFinished)
            {
                Pause();
                var result = MatchResult.FromSnapshot(snapshot, training ? "Тренировка" : "Локальный матч");
                _lastReplay = new Replay(result, recording.Finish(), training ? _practiceSource : null);
                _currentResult = result;
                _selectedResult = null;
                if (training) _practiceSummary = result;
                else _matchSummary = result;
                ShowFinish(result);
                _results.Save(result);
            }
        });
    }

    private void RefreshSimulation(GameSnapshot? snapshot = null)
    {
        if (ActiveEngine is null) return;
        snapshot ??= ActiveEngine.Snapshot();
        _board?.Show(snapshot);
        if (snapshot.IsFinished)
        {
            bool training = _section == "Тренировка";
            if ((training ? _practiceSummary : _matchSummary) is { } summary)
                ShowFinish(summary);
        }
        if (_section == "Тренировка" && _practiceController is { CurrentLine: > 0 } script &&
            _trainingDiagnostics is not null && _practiceSource == _trainingDraft)
        {
            if (_trainingEditor is ScriptEditor editor) editor.MarkLine(script.CurrentLine);
            _trainingDiagnostics.ForeColor = Theme.Accent;
            _trainingDiagnostics.Text = $"Тик {snapshot.Tick}   ·   Строка {script.CurrentLine}";
        }
        _progress?.SetTick(snapshot.Tick, ActiveEngine.MaxTicks);
        RenderPlayers(snapshot);
        if (!_running) UpdatePlayback();
    }

    private void RenderPlayers(GameSnapshot snapshot)
    {
        if (_playersPanel is { } roster && _playerHeader != null)
        {
            _playerHeader.Text = $"  В игре  {snapshot.Snakes.Count(p => p.IsActive)} / {snapshot.Snakes.Count}";
            if (roster.Controls.Count != snapshot.Snakes.Count)
            {
                roster.SuspendLayout();
                while (roster.Controls.Count > 0) roster.Controls[0].Dispose();
                roster.RowStyles.Clear();
                roster.RowCount = snapshot.Snakes.Count;
                roster.MaximumSize = new Size(0, 118 * roster.RowCount);
                for (int i = 0; i < roster.RowCount; i++)
                {
                    roster.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / roster.RowCount));
                    roster.Controls.Add(new ScoreCard(), 0, i);
                }
                roster.ResumeLayout();
            }
            for (int i = 0; i < roster.Controls.Count; i++)
                ((ScoreCard)roster.Controls[i]).UpdatePlayer(snapshot.Snakes[i]);
        }
    }

    private (StyledButton Start, StyledButton Pause) PlaybackButtons(Action start)
    {
        _playButton = new StyledButton("Запустить", true) { AccessibleDescription = "Запуск (F5)" };
        _playButton.Click += (_, _) => start();
        _pauseButton = new StyledButton("Пауза") { AccessibleDescription = "Пауза (F5)" };
        _pauseButton.Click += (_, _) => Pause();
        return (_playButton, _pauseButton);
    }

    private void UpdatePlayback()
    {
        if (_playButton == null || _pauseButton == null) return;
        bool paused = !_running && ActiveEngine is { Tick: > 0, IsFinished: false };
        _playButton.Text = paused ? "Продолжить" : _section == "Тренировка" ? "Запустить" : "Старт";
        _playButton.Enabled = !_running;
        _pauseButton.Enabled = _running;
    }

    private void SafeAction(Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            Pause();
            MessageBox.Show(this, ex.Message, "Не удалось выполнить действие", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static Panel Page(string title)
    {
        var page = new Panel { BackColor = Theme.Background };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Background };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bool showTitle = !TournamentTabs.Contains(title) && title != "Результаты матча" && title != "История матчей";
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, showTitle ? 58 : 0));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.Controls.Add(layout);
        page.Tag = layout;
        if (!showTitle) return page;
        var head = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        head.Controls.Add(Label(title, 19, FontStyle.Bold, Theme.Text, 0, 28, 760));
        layout.Controls.Add(head, 0, 0);
        return page;
    }

    private static VerticalStackPanel PageBody(Panel page)
    {
        var body = new VerticalStackPanel { Margin = Padding.Empty };
        ((TableLayoutPanel)page.Tag!).Controls.Add(body, 0, 1);
        return body;
    }

    private static Label Label(string text, float size, FontStyle style, Color color, int y, int x, int width) => new GridLabel()
    {
        Text = text, Font = Theme.Font(size, style), ForeColor = color,
        BackColor = Color.Transparent, AutoSize = false, Location = new Point(x, y),
        Size = new Size(width, size >= 19 ? 44 : size >= 13 ? 30 : 24), AutoEllipsis = true, UseMnemonic = false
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
        if (input is ScriptEditor script)
        {
            frame.Padding = new Padding(6, inset, inset, inset);
            frame.Controls.Add(script.CreateNumbers());
        }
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
