using SnakeArena.Core.Scripting;
using SnakeArena.WinForms.UI.Controls;

namespace SnakeArena.WinForms.UI;

public sealed partial class MainForm
{
    // Черновик хранит редактируемое имя и текст до сохранения алгоритма.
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

    // Ставим выбранный алгоритм в первый слот и открываем настройки нового турнира.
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
        var page = Page("Алгоритмы");
        var column = PageBody(page);
        var names = _scriptStorage.ListNames();
        var header = new CardPanel { Height = 68, Padding = new Padding(20, 12, 20, 12) };
        var heading = Label($"Мои алгоритмы   ·   {names.Count}", 15, FontStyle.Bold, Theme.Text, 0, 0, 0);
        heading.Dock = DockStyle.Fill;
        heading.TextAlign = ContentAlignment.MiddleLeft;
        heading.Padding = new Padding(0, 0, 16, 0);
        header.Controls.Add(heading);
        var create = new StyledButton(_drafts.ContainsKey("") ? "Продолжить черновик" : "Создать алгоритм", true)
            { Dock = DockStyle.Right, Width = 212 };
        create.Click += (_, _) => OpenEditor("");
        header.Controls.Add(create);
        column.Controls.Add(header);

        void AddStrategy(string key, string name, BuiltInScript? item = null)
        {
            var row = new CardPanel { Height = 80, Padding = new Padding(20, 12, 20, 12) };
            string description = item?.Description ?? "Мой алгоритм";
            try
            {
                if (item != null && SourceFor(key) != item.Original) description = "Изменённая версия";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { description = "Файл алгоритма недоступен"; }
            if (_drafts.ContainsKey(key)) description = "Есть черновик";
            var details = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 16, 0) };
            var title = Label(name, 12, FontStyle.Bold, Theme.Text, 0, 0, 0);
            title.Dock = DockStyle.Top;
            var status = Label(description, 9, FontStyle.Regular, Theme.Muted, 0, 0, 0);
            status.Dock = DockStyle.Fill;
            details.Controls.AddRange([status, title]);
            var edit = new StyledButton("Изменить");
            var train = new StyledButton("Тренировка");
            var use = new StyledButton("В турнир");
            var actions = ButtonRow(edit, train, use);
            actions.Dock = DockStyle.Right;
            actions.Width = 404;
            actions.Padding = new Padding(0, 7, 0, 7);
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
            row.Controls.AddRange([details, actions]);
            column.Controls.Add(row);
        }

        foreach (var name in names) AddStrategy("script:" + name, name);
        column.Controls.Add(Label("Встроенные стратегии", 10, FontStyle.Bold, Theme.Muted, 0, 0, 300));
        foreach (var item in BuiltInScript.All) AddStrategy(item.Key, item.Name, item);
        return page;
    }

    private Control BuildAlgorithmEditor()
    {
        var draft = _drafts[_editing];
        var builtIn = BuiltIn(_editing);
        var page = Page(_editing == "" ? "Новый алгоритм" : "Редактирование");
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
        var nameLabel = Label("Название", 9, FontStyle.Bold, Theme.Muted, 0, 0, 160);
        nameLabel.Dock = DockStyle.Top;
        nameLabel.Height = 26;
        var nameFrame = InputFrame(name, 10);
        nameFrame.Dock = DockStyle.Top;
        nameFrame.Height = 40;
        var caption = Label("Команды", 9, FontStyle.Bold, Theme.Muted, 0, 0, 160);
        caption.Dock = DockStyle.Top;
        caption.Height = 34;
        caption.TextAlign = ContentAlignment.MiddleLeft;
        var code = new ScriptEditor { Text = draft.Source, Font = Theme.Code(11),
            BackColor = Theme.Ink, ForeColor = Theme.Text };
        var editor = InputFrame(code, 12);
        editor.Dock = DockStyle.Fill;
        var feedback = Label("", 9, FontStyle.Regular, Theme.Muted, 0, 0, 300);
        feedback.TextChanged += (_, _) => feedback.Visible = feedback.Text.Length > 0;
        feedback.Visible = false;
        feedback.Dock = DockStyle.Bottom;
        feedback.Padding = new Padding(0, 8, 0, 0);
        feedback.Height = 50;
        code.TextChanged += (_, _) => { draft.Source = code.Text; feedback.Text = ""; };
        card.Controls.AddRange([editor, feedback, caption, nameFrame, nameLabel]);
        StyledButton? helpButton = null;
        if (builtIn != null)
        {
            var restore = new StyledButton("Вернуть оригинал") { Dock = DockStyle.Bottom, Height = 38 };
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
            ("собирать · расти", "Один шаг к выгодной награде или к еде для роста."),
            ("маневрировать", "Один шаг в сторону простора с учётом ходов соперников."),
            ("если еда слева то", "Условие выбирает ветку. Движение задайте на следующей строке."),
            ("иначе · конец", "«Иначе» задаёт запасной вариант. Закройте каждый блок словом «конец»."),
            ("спереди · слева · справа", "Направление отсчитывается от головы змейки."),
            ("еда · бонус · змейка", "Змейка — голова или тело, включая своё."),
            ("если встреча то", "При шаге прямо обе змейки столкнутся, если соперник не свернёт."),
            ("стена · препятствие", "Стена — край поля. Препятствие — край поля или блок."),
            ("пусто · свободно", "Свободно — пустая клетка, еда или бонус."),
            ("если бонус справа 3 то", "Проверка ровно третьей клетки. Можно от 1 до 8, по умолчанию 1."),
            ("не · и · или", "Сначала отрицание, затем «и», затем «или». До 16 проверок."),
            ("повторить(4) … конец", "Повторить вложенные команды от 1 до 100 раз."),
            ("Tab и Shift+Tab", "Добавить или убрать отступ у строки или выделенного блока."),
            ("Без команды движения", "Если весь скрипт пропустил ход, змейка выбывает. Укажите запасной ход.")
        })
        {
            var entry = new Panel { Height = 72 };
            var commandLabel = Label(command, 10, FontStyle.Bold, Theme.Accent, 0, 0, 0);
            commandLabel.Dock = DockStyle.Top;
            var note = Label(hint, 9, FontStyle.Regular, Theme.Muted, 0, 0, 0);
            note.Dock = DockStyle.Fill;
            entry.Controls.AddRange([note, commandLabel]);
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
                SelectDiagnostic(code, parsed.Diagnostics[0]);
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
        var back = new StyledButton("Библиотека");
        check.Click += (_, _) => Check();
        save.Click += (_, _) => Save(false);
        tournament.Click += (_, _) => Save(true);
        back.Click += (_, _) => Navigate("Алгоритмы");
        var actions = BlockEditor.ShowInMenu
            ? ButtonRow(back, BlockEditor.ButtonFor(code), check, save)
            : ButtonRow(back, check, save);
        actions.Margin = card.Margin;
        layout.Controls.Add(actions, 0, 1);
        layout.Controls.Add(ButtonRow(tournament), 1, 1);
        return page;
    }
}
