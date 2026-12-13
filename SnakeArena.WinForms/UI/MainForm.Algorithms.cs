using SnakeArena.Core.Scripting;
using SnakeArena.WinForms.UI.Controls;

namespace SnakeArena.WinForms.UI;

public sealed partial class MainForm
{
    private sealed class Draft(string name, string source)
    {
        public readonly string Original = source;
        public string Name = name;
        public string Source = source;
    }

    private readonly Dictionary<string, Draft> _drafts = new(StringComparer.OrdinalIgnoreCase);
    private string _editing = "";

    private void InvalidateMatchPreview()
    {
        if (_match?.Tick == 0) _match = null;
    }

    private void AssignToTournament(string key)
    {
        _playerChoices[0] = key;
        InvalidateMatchPreview();
        Navigate("Новый турнир");
    }

    private void OpenEditor(string key)
    {
        if (!_drafts.ContainsKey(key))
        {
            var source = key.Length == 0
                ? """
                  # Один выбор на каждом ходу
                  если еда слева или бонус слева то
                      влево
                  иначе
                      если свободно спереди то
                          вперед(1)
                      иначе
                          вправо
                      конец
                  конец
                  """
                : SourceFor(key);
            _drafts[key] = new Draft(key == "" ? "" : BuiltIn(key)?.Name ?? key[7..], source);
        }
        _editing = key;
        Navigate("Редактор алгоритма");
    }

    private Control BuildAlgorithms()
    {
        var page = Page("Алгоритмы", "Пишите стратегии на языке Snake и назначайте их участникам турнира.");
        var column = PageBody(page);
        var names = _scriptStorage.ListNames();
        var header = new CardPanel { Height = 96 };
        header.Controls.Add(Label($"Мои алгоритмы   ·   {names.Count}", 15, FontStyle.Bold, Theme.Text, 14, 20, 430));
        header.Controls.Add(Label("Сохранённые стратегии доступны на этом компьютере.", 10,
            FontStyle.Regular, Theme.Muted, 52, 20, 480));
        var create = new StyledButton(_drafts.ContainsKey("") ? "Продолжить черновик" : "+  Создать алгоритм", true)
            { Size = new Size(212, 44) };
        header.Resize += (_, _) => create.Location = new Point(header.Width - 232, 26);
        create.Click += (_, _) => OpenEditor("");
        header.Controls.Add(create);
        column.Controls.Add(header);

        void AddStrategy(string key, string name, BuiltInScript? item = null)
        {
            var row = new CardPanel { Height = 88 };
            bool modified = item != null && SourceFor(key) != item.Original;
            string description = modified ? "Изменённая версия" : item?.Description ?? "Локальный скрипт  ·  .snake";
            if (_drafts.ContainsKey(key)) description = "Есть черновик";
            var title = Label(name, 13, FontStyle.Bold, item == null ? Theme.Accent : Theme.Gold, 12, 20, 320);
            var status = Label(description, 9, FontStyle.Regular, Theme.Muted, 46, 20, 250);
            var edit = new StyledButton(item == null ? "Изменить" : "Код и правка") { Size = new Size(132, 42) };
            var train = new StyledButton("Тренировка") { Size = new Size(128, 42) };
            var use = new StyledButton("В турнир  →") { Size = new Size(128, 42) };
            row.Resize += (_, _) =>
            {
                use.Location = new Point(row.Width - 148, 23);
                train.Location = new Point(use.Left - 140, 23);
                edit.Location = new Point(train.Left - 144, 23);
                title.Width = status.Width = Math.Max(1, edit.Left - 40);
            };
            edit.Click += (_, _) => SafeAction(() => OpenEditor(key));
            train.Click += (_, _) => SafeAction(() =>
            {
                _trainingDraft = SourceFor(key);
                _trainingName = TrainingName(key);
                _practice = null;
                Navigate("Тренировка");
            });
            use.Click += (_, _) => SafeAction(() =>
            {
                _ = ControllerFor(key);
                AssignToTournament(key);
            });
            row.Controls.AddRange([title, status, edit, train, use]);
            column.Controls.Add(row);
        }

        foreach (var name in names) AddStrategy("script:" + name, name);
        column.Controls.Add(Label("ВСТРОЕННЫЕ СТРАТЕГИИ", 10, FontStyle.Bold, Theme.Muted, 0, 0, 300));
        foreach (var item in BuiltInScript.All) AddStrategy(item.Key, item.Name, item);
        return page;
    }

    private Control BuildAlgorithmEditor()
    {
        var draft = _drafts[_editing];
        var builtIn = BuiltIn(_editing);
        var page = Page(_editing == "" ? "Новый алгоритм" : "Редактирование",
            "Команды выполняются по порядку. После последней строки змейка начинает программу сначала.");
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty,
            Padding = new Padding(28, 0, 28, 24), ColumnCount = 2, RowCount = 2 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 302));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        ((TableLayoutPanel)page.Tag!).Controls.Add(layout, 0, 1);

        var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(16), Margin = new Padding(0,0,12,0) };
        var name = new TextBox { Text = draft.Name, PlaceholderText = "Название алгоритма",
            BorderStyle = BorderStyle.None, BackColor = Theme.SurfaceAlt, ForeColor = Theme.Text, Font = Theme.Font(11) };
        name.TextChanged += (_, _) => draft.Name = name.Text;
        var nameLabel = Label("НАЗВАНИЕ", 9, FontStyle.Bold, Theme.Muted, 0, 0, 160);
        nameLabel.Dock = DockStyle.Top;
        nameLabel.Height = 26;
        var nameFrame = InputFrame(name, 10);
        nameFrame.Dock = DockStyle.Top;
        nameFrame.Height = 40;
        var caption = Label("КОМАНДЫ    ·    Ctrl+Shift+F — выровнять код", 9, FontStyle.Bold, Theme.Muted, 0, 0, 160);
        caption.Dock = DockStyle.Top;
        caption.Height = 34;
        caption.TextAlign = ContentAlignment.MiddleLeft;
        var code = new ScriptEditor { Text = draft.Source, Font = new Font("Cascadia Mono", 11),
            BackColor = Theme.Background, ForeColor = Theme.Text };
        var editor = InputFrame(code, 12);
        editor.Dock = DockStyle.Fill;
        var feedback = Label(builtIn != null ? "Сохраните с тем же именем для замены или задайте новое для копии."
            : _editing.Length == 0 ? "Кнопка «Сохранить и в турнир» назначит скрипт участнику 1."
            : "Изменение названия сохранит отдельную копию.", 9, FontStyle.Regular, Theme.Muted, 0, 0, 300);
        feedback.Dock = DockStyle.Bottom;
        feedback.Padding = new Padding(0, 8, 0, 0);
        feedback.Height = 50;
        code.TextChanged += (_, _) => { draft.Source = code.Text; feedback.Text = ""; };
        card.Controls.AddRange([editor, feedback, caption, nameFrame, nameLabel]);
        StyledButton? helpButton = null;
        if (builtIn != null)
        {
            var restore = new StyledButton("Вернуть оригинал") { Dock = DockStyle.Top, Height = 36 };
            restore.Click += (_, _) =>
            {
                code.SelectAll();
                code.SelectedText = builtIn.Original;
                code.Select(0, 0);
                code.ScrollToCaret();
                name.Text = builtIn.Name;
                feedback.ForeColor = Theme.Muted;
                feedback.Text = "Оригинал загружен. Нажмите «Сохранить», чтобы применить.";
            };
            helpButton = restore;
        }
        layout.Controls.Add(card, 0, 0);

        var help = new CardPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(12) };
        var guide = new VerticalStackPanel(8) { BackColor = Theme.Surface };
        help.Controls.Add(guide);
        if (helpButton != null) help.Controls.Add(helpButton);
        guide.Controls.Add(Label("Справочник", 14, FontStyle.Bold, Theme.Text, 0, 0, 240));
        foreach (var (command, hint) in new[]
        {
            ("вперед(3) · влево · вправо", "От 1 до 1000 шагов прямо. Поворот включает шаг."),
            ("если еда слева то", "Условие выбирает ветку. Движение задайте на следующей строке."),
            ("иначе · конец", "«Иначе» задаёт запасной вариант. Закройте каждый блок словом «конец»."),
            ("спереди · слева · справа", "Направление отсчитывается от головы змейки."),
            ("еда · бонус · змейка", "Змейка — любое тело, в том числе своё."),
            ("стена · препятствие", "Стена — край поля. Препятствие — край поля или блок."),
            ("пусто · свободно", "Свободно — пустая клетка, еда или бонус."),
            ("если бонус справа 3 то", "Проверка ровно третьей клетки. Можно от 1 до 8, по умолчанию 1."),
            ("не · и · или", "Сначала отрицание, затем «и», затем «или». До 16 проверок."),
            ("повторить(4) … конец", "Повторить вложенные команды от 1 до 100 раз."),
            ("Tab и Shift+Tab", "Добавить или убрать отступ у строки или выделенного блока."),
            ("Без команды движения", "Если весь скрипт пропустил ход, змейка выбывает. Укажите запасной ход.")
        })
        {
            var entry = new Panel { Height = 68 };
            entry.Controls.Add(Label(command, 10, FontStyle.Bold, Theme.Accent, 0, 0, 238));
            var note = Label(hint, 9, FontStyle.Regular, Theme.Muted, 24, 0, 238);
            note.Height = 44;
            entry.Controls.Add(note);
            guide.Controls.Add(entry);
        }
        layout.Controls.Add(help, 1, 0);

        bool Check()
        {
            var parsed = _scriptParser.Parse(code.Text);
            feedback.ForeColor = parsed.Program is null ? Theme.Danger : Theme.Accent;
            feedback.Text = parsed.Program is null ? parsed.Diagnostics[0].ToString() : "Синтаксис проверен.";
            if (parsed.Program is null)
            {
                int line = parsed.Diagnostics[0].Line - 1;
                code.Select(Math.Max(0, code.GetFirstCharIndexFromLine(line)), code.Lines.ElementAtOrDefault(line)?.Length ?? 0);
                code.Focus();
                code.ScrollToCaret();
            }
            return parsed.Program is not null;
        }

        void Save(bool assign)
        {
            if (!Check()) return;
            string title = name.Text.Trim();
            bool updateBuiltIn = builtIn != null && title.Equals(builtIn.Name, StringComparison.OrdinalIgnoreCase);
            string key = updateBuiltIn ? _editing : "script:" + title;
            try
            {
                if (title.Length == 0) throw new ArgumentException("Введите название алгоритма.");
                bool update = key.Equals(_editing, StringComparison.OrdinalIgnoreCase);
                if (!update && _scriptStorage.ListNames().Contains(title, StringComparer.OrdinalIgnoreCase))
                    throw new ArgumentException("Такое название уже занято. Выберите другое.");
                if (update && SourceFor(_editing) != draft.Original)
                    throw new ArgumentException("Скрипт изменён вне редактора. Сохраните под другим названием.");
                if (updateBuiltIn) _overrides.Save(builtIn!.Name, code.Text);
                else _scriptStorage.Save(title, code.Text);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                feedback.Text = ex.Message;
                feedback.ForeColor = Theme.Danger;
                return;
            }
            _drafts.Remove(_editing);
            InvalidateMatchPreview();
            if (assign) AssignToTournament(key);
            else Navigate("Алгоритмы");
        }

        var check = new StyledButton("Проверить");
        var save = new StyledButton("Сохранить");
        var tournament = new StyledButton("Сохранить и в турнир", true);
        var back = new StyledButton("←  Библиотека");
        check.Click += (_, _) => Check();
        save.Click += (_, _) => Save(false);
        tournament.Click += (_, _) => Save(true);
        back.Click += (_, _) => Navigate("Алгоритмы");
        var actions = ButtonRow(back, check, save);
        actions.Margin = card.Margin;
        layout.Controls.Add(actions, 0, 1);
        layout.Controls.Add(ButtonRow(tournament), 1, 1);
        return page;
    }
}
