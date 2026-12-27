using SnakeArena.Core.Storage;
using SnakeArena.WinForms.UI;
using SnakeArena.WinForms.UI.Controls;

namespace SnakeArena.WinFormsTests;

internal static class Program
{
    // DrawToBitmap рисует на чистой поверхности. В графическом буфере кнопки могут остаться
    // текст и рамка предыдущего элемента.
    private sealed class PaintProbe : Control
    {
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        private byte[] PaintOver(StyledButton button, Color previous)
        {
            using var bitmap = new Bitmap(button.Width, button.Height);
            using (var graphics = Graphics.FromImage(bitmap))
            using (var args = new PaintEventArgs(graphics, button.ClientRectangle))
            {
                graphics.Clear(previous);
                if (previous == Color.Magenta)
                    TextRenderer.DrawText(graphics, "В игре  2 / 2", button.Font, Point.Empty, Color.White);
                InvokePaint(button, args);
            }
            using var output = new MemoryStream();
            bitmap.Save(output, System.Drawing.Imaging.ImageFormat.Bmp);
            return output.ToArray();
        }

        internal bool CoversBuffer(StyledButton button) =>
            PaintOver(button, Color.Black).AsSpan().SequenceEqual(PaintOver(button, Color.Magenta));

        internal bool HoverAndLeave(StyledButton button)
        {
            const int MouseMove = 0x0200, MouseLeave = 0x02A3;
            SendMessage(button.Handle, MouseLeave, 0, 0);
            var before = PaintOver(button, Color.Black);
            SendMessage(button.Handle, MouseMove, 0, (6 << 16) | 6);
            button.Refresh();
            var hover = PaintOver(button, Color.Black);
            bool clean = CoversBuffer(button);
            SendMessage(button.Handle, MouseLeave, 0, 0);
            button.Refresh();
            return clean && !before.AsSpan().SequenceEqual(hover) &&
                before.AsSpan().SequenceEqual(PaintOver(button, Color.Magenta));
        }
    }

    private static IEnumerable<Control> Children(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (!child.Visible) continue;
            yield return child;
            foreach (var nested in Children(child)) yield return nested;
        }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        using var guard = new System.Threading.Timer(_ =>
        {
            Console.Error.WriteLine("WinForms test timed out.");
            Environment.Exit(2);
        }, null, 45000, Timeout.Infinite);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var data = Directory.CreateTempSubdirectory("ArenaUI-");
        using var form = new MainForm(data.FullName, args.Length > 1 ? args[1] : MainForm.LocalServer)
        {
            ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            Location = new Point(-10000, -10000)
        };
        Control.CheckForIllegalCrossThreadCalls = true;
        int exitCode = 1;
        form.Shown += (_, _) => form.BeginInvoke(() =>
        {
            try { exitCode = Run(args, form, data); }
            finally { form.Close(); }
        });
        Application.Run(form);
        return exitCode;
    }

    private static int Run(string[] args, MainForm form, DirectoryInfo data)
    {
        var failed = 0;
        void Check(bool ok, string description)
        {
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {description}");
            if (!ok) failed++;
        }
        IEnumerable<Control> Views() => Children(form);
        StyledButton Button(string text) => Views().OfType<StyledButton>().Single(b => b.Text == text);
        void Click(string text) => Button(text).PerformClick();
        void Key(Keys key)
        {
            var message = Message.Create(form.Handle, 0x100, (IntPtr)key, IntPtr.Zero);
            if (!form.PreProcessMessage(ref message)) throw new Exception($"Key not handled: {key}");
        }
        bool Has(string text) => Views().Any(c => c.Text.Contains(text));
        var layoutIssues = new HashSet<string>();
        using var paint = new PaintProbe();
        var stalePixels = new HashSet<string>();
        void Capture(string name)
        {
            foreach (var b in Views().OfType<StyledButton>())
            {
                if (b.Text == "Блоки") layoutIssues.Add($"{name}: block editor is exposed");
                if (!paint.CoversBuffer(b)) stalePixels.Add(b.Text);
                foreach (Control sibling in b.Parent!.Controls)
                    if (sibling != b && sibling.Visible && sibling is StyledButton or Label or TextBox &&
                        b.Bounds.IntersectsWith(sibling.Bounds))
                        layoutIssues.Add($"{name}: '{b.Text}' overlaps '{sibling.Text}'");
                var size = TextRenderer.MeasureText(b.Text, b.Font, Size.Empty,
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                int inset = b.TextAlign == ContentAlignment.MiddleLeft ? 34 : 8;
                if (size.Width + inset > b.Width || size.Height + 4 > b.Height)
                    layoutIssues.Add($"{name}: '{b.Text}' needs {size.Width + inset}x{size.Height + 4}, has {b.Width}x{b.Height}");
                if (b.Text.IndexOfAny(['▶', '←', '→', '✓', '▴', '▾', '●']) >= 0 || b.Text.Any(char.IsSurrogate))
                    layoutIssues.Add($"{name}: unexpected glyph in '{b.Text}'");
            }
            if (Has("ГОТОВО К ЗАПУСКУ") || Has("АРЕНА    /") || Has("РЕДАКТИРОВАНИЕ"))
                layoutIssues.Add($"{name}: redundant status");
            if (args.Length == 0 || args[0] == "-") return;
            Directory.CreateDirectory(args[0]);
            using var image = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
            image.Save(Path.Combine(args[0], name + ".png"));
        }

        static void WaitFor(Func<bool> ready, string condition)
        {
            Console.WriteLine("Waiting: " + condition);
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            while (!ready())
            {
                if (elapsed.Elapsed.TotalSeconds > 10) throw new TimeoutException(condition);
                Application.DoEvents();
                Thread.Sleep(10);
            }
        }
        var appearanceButton = Button("Оформление");
        Check(appearanceButton.Width < Button("Главная").Width && appearanceButton.Height < Button("Главная").Height &&
            appearanceButton.Parent is not FlowLayoutPanel, "Compact appearance button outside navigation list");
        string[] nested = ["повторить(2)", "если еда слева то", "влево", "иначе", "вперед(1)", "конец", "конец"];
        Check(BlockEditor.SpanAt(nested, 0) == 7 && BlockEditor.SpanAt(nested, 1) == 5,
            "Nested blocks move with their closing commands");
        using (var cards = new BlockEditor(string.Join("\n", nested)))
        {
            Check(cards.Source.ReplaceLineEndings("\n") == string.Join("\n", nested), "Block import preserves source");
            cards.StartPosition = FormStartPosition.Manual;
            cards.Location = new Point(-10000, -10000);
            cards.ShowInTaskbar = false;
            cards.Show(form);
            void Press(string label) => Children(cards).OfType<Button>().Single(b => b.Text == label).PerformClick();
            Press("Очистить");
            Press("Повторить N раз");
            Press("Вперёд на");
            Press("Вправо");
            Check(cards.Source.ReplaceLineEndings("\n") == "повторить(3)\n    вперед(3)\n    вправо\nконец" &&
                new SnakeArena.Core.Scripting.ScriptParser().Parse(cards.Source).Program != null, "Blocks produce valid .snake code");
            Press("Отменить шаг");
            Check(!cards.Source.Contains("вправо"), "Undo one block");
            Press("Очистить");
            Press("Собирать");
            Press("Расти");
            Press("Маневрировать");
            Check(cards.Source.ReplaceLineEndings("\n") == "собирать\nрасти\nманеврировать" &&
                new SnakeArena.Core.Scripting.ScriptParser().Parse(cards.Source).Program != null, "Planner blocks");
            cards.Close();
        }
        var testPath = Path.Combine(data.FullName, "profile-test.json");
        var appearance = new SnakeArena.WinForms.UI.Appearance { ThemeIndex = 2 };
        appearance.Looks[1] = new(3, 2, 5, 1);
        appearance.Save(testPath);
        var restoredProfile = SnakeArena.WinForms.UI.Appearance.Read(testPath);
        Check(restoredProfile.ThemeIndex == 2 && restoredProfile.Looks[1] == appearance.Looks[1] &&
            restoredProfile.Looks[0] != restoredProfile.Looks[1], "Separate persistent profiles");
        File.WriteAllText(testPath, "{");
        Check(SnakeArena.WinForms.UI.Appearance.Read(testPath).ThemeIndex == 0, "Broken file uses defaults");
        Capture("home");
        form.Size = form.MinimumSize;
        Capture("home-small");
        Click("Оформление");
        Check(appearanceButton.Selected && Views().OfType<ComboBox>().Count() == 6,
            "Appearance opens inside main navigation");
        Capture("appearance-small");
        ComboBox ThemePicker() => Views().OfType<ComboBox>().Single(c => c.AccessibleName == "Тема интерфейса");
        ThemePicker().SelectedIndex = 1;
        Click("Применить");
        Views().OfType<TextBox>().Single().Text = "Черновик";
        Click("Отменить изменения");
        Check(ThemePicker().SelectedIndex == 1 && Views().OfType<TextBox>().Single().Text == "",
            "Cancel restores applied appearance");
        ThemePicker().SelectedIndex = 0;
        Click("Применить");
        Click("Главная");
        Click("Играть по сети");
        Check(Has("Создать комнату") && Views().OfType<ScriptEditor>().Single().Text.Contains("если"),
            "Home opens online setup with a built-in strategy");
        Click("Главная");
        form.Size = new Size(1100, 850);
        Capture("home-narrow");
        form.Size = new Size(1720, 960);
        Capture("home-wide");
        form.Size = new Size(1320, 820);
        Click("Турнир");
        Capture("setup");
        Click("Сохранить");
        Check(Has("Сохранено"), "Settings saved without dialog");
        var width = Views().OfType<NumericUpDown>().Single(input => input.Maximum == 80);
        width.Value++;
        Check(Has("Сохранить") && !Has("Сохранено"), "Changing settings clears confirmation");
        width.Value--;
        Click("Запустить матч");
        Check(Button("Пауза").Enabled && !Button("Старт").Enabled, "Separate start and pause actions while running");
        Key(Keys.F5);
        Check(Button("Старт").Enabled && !Button("Пауза").Enabled, "F5 pauses before the first tick");
        Click("Шаг");
        Click("Заново");
        Check(Has("ТИК 0000") && Button("Пауза").Enabled, "Restart resets and runs");
        Click("Стоп");
        Check(Has("ТИК 0000") && Button("Старт").Enabled && !Button("Пауза").Enabled, "Stop resets without running");
        Key(Keys.F10);
        Check(Button("Продолжить").Primary, "Step changes playback button to Resume");
        Click("Продолжить");
        Click("Пауза");
        Check(Has("ТИК 0001"), "Pause button preserves the current step");
        Check(Has("ТИК 0001"), "Single tournament step");
        Check(Button("Турнир").Selected, "Match stays under Tournament");
        Capture("match");
        Click("Скорость  ×1");
        Check(Has("Скорость  ×2"), "Playback speed changed without advancing");
        form.Size = form.MinimumSize;
        Capture("match-small");
        Check(Views().OfType<ScoreCard>().All(c => c.Width > 200 && c.Height >= 72), "All player cards fit at minimum size");
        form.Size = new Size(1320, 820);
        Click("Главная");
        Capture("paused");
        Click("Продолжить");
        Click("Пауза");
        Check(Has("ТИК 0001"), "Resume from home");
        Click("Тренировка");
        Check(Has("Скорость  ×1"), "Independent training speed");
        Check(Views().OfType<ScriptEditor>().Any(), "Training opens editor after tournament");
        var editor = Views().OfType<ScriptEditor>().Single();
        Capture("practice");
        var source = editor.Text;
        editor.Select(source.IndexOf("вперед", StringComparison.Ordinal), 1);
        Check(editor.SelectionColor.ToArgb() == Theme.Accent.ToArgb(), "Movement keyword highlighted");
        editor.Select(editor.TextLength, 0);
        editor.SelectedText = "\nвправо";
        Check(editor.SelectionStart == editor.TextLength, "Highlight preserves caret");
        editor.Undo();
        Check(editor.Text == source, "Undo ignores color changes");
        editor.Redo();
        Check(editor.Text == source + "\nвправо", "Redo restores edited code");
        editor.Text = source;
        editor.Select(source.IndexOf("вперед", StringComparison.Ordinal), 1);
        Check(editor.SelectionColor.ToArgb() == Theme.Accent.ToArgb(), "Reload restores colors in common prefix");
        editor.Select(0, 0);
        for (int i = 0; i < 9; i++) Click("Шаг");
        Check(editor.MarkerLine == 5 && !editor.IsError, "Execution marker follows the loop");
        Capture("step");
        editor.Text = "вперед(3)";
        Click("Шаг");
        Check(Has("Тик 1"), "Independent training step");
        Click("Продолжить");
        editor.Text = "влево\nошибка";
        Check(!Button("Пауза").Enabled && Button("Запустить").Enabled, "Editing pauses previous program");
        Click("Проверить");
        Check(editor.SelectedText == "ошибка", "First invalid line selected");
        Check(editor.IsError && editor.MarkerLine == 2, "Diagnostic marker points to the invalid line");
        Capture("error");
        Click("Шаг");
        Check(Has("Строка 2") && !Has("ГОТОВО К ЗАПУСКУ"), "Invalid code cannot appear ready");
        editor.Text = "влево\nвперед(10)";
        for (int i = 0; i < 3; i++) Click("Шаг");
        Capture("training-finish");
        Check(Button("К полю").Enabled && Button("Результаты").Enabled, "Finish actions available immediately");
        Check(Has("К полю") && Button("Запустить").Enabled, "Solo wall collision");
        Click("Турнир");
        Click("Симуляция");
        Check(Has("ТИК 0001"), "Paused tournament restored");
        Check(Has("Скорость  ×2"), "Tournament speed restored");
        Click("История");
        Click("Открыть");
        Check(Has("Столкновение со стеной"), "Training result saved");
        Capture("result");
        Click("Повтор");
        Check(Has("ТИК 0000") && !Button("Назад").Enabled, "Replay starts at the initial position");
        Click("Вперёд");
        Check(Has("ТИК 0001"), "Replay can step forward");
        Click("Назад");
        Click("Смотреть");
        Click("Пауза");
        Check(Has("ТИК 0000"), "Replay can step back and pause");
        for (int i = 0; i < 3; i++) Click("Вперёд");
        Check(Has("ТИК 0003") && !Button("Вперёд").Enabled &&
            Views().OfType<ScoreCard>().Single().AccessibleName!.Contains("Столкновение со стеной"), "Replay reaches the same final state");
        var trace = Views().OfType<ScriptEditor>().Single();
        Check(trace.ReadOnly && trace.MarkerLine == 2 && trace.Text == "влево\nвперед(10)", "Replay shows the executed line of the saved program");
        Key(Keys.Home);
        Key(Keys.Right);
        Check(trace.MarkerLine == 1 && Has("ТИК 0001"), "Keyboard seek updates the line marker");
        Key(Keys.End);
        Check(Has("ТИК 0003") && trace.MarkerLine == 2, "End jumps to the final command");
        Click("Сначала");
        WaitFor(() => Has("ТИК 0003") && !Button("Вперёд").Enabled, "Replay timer reaches the end");
        Check(Has("Сначала") && trace.MarkerLine == 2, "Replay stops at the last frame");
        Capture("replay");
        Click("К результатам");
        Click("Все матчи");
        Check(Views().Count(c => c.Text == "Открыть") == 1, "Replay does not duplicate history");
        Click("Симуляция");
        Check(Has("ТИК 0001"), "Replay preserves paused match");
        form.Size = form.MinimumSize;
        Click("Сетевая игра");
        Check(!Has("Начать матч") && !Has("Готов"), "Room actions hidden before joining");
        Click("Войти");
        Check(Has("шестизначный"), "Missing room code diagnosed locally");
        Click("Главная");
        Click("Сетевая игра");
        var config = Path.Combine(data.FullName, "server.txt");
        Check(MainForm.ReadServer(data.FullName) == MainForm.LocalServer, "Missing server file uses local server");
        File.WriteAllText(config, "https://example.org/arena/demo/\n");
        Check(MainForm.ReadServer(data.FullName) == "https://example.org/arena/demo", "HTTPS server retains the path");
        File.WriteAllText(config, "bad address");
        Check(MainForm.ReadServer(data.FullName) == MainForm.LocalServer, "Invalid server file uses local server");
        Capture("online");
        if (args.Length > 1)
        {
            using var guest = new MainForm(data.FullName, "https://example.org/arena")
            {
                ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Location = new Point(-10000, -10000)
            };
            guest.Show();
            StyledButton GuestButton(string caption) => Children(guest).OfType<StyledButton>().Single(b => b.Text == caption);
            guest.OpenOnline(2);
            Check(guest.OnlineAddress == MainForm.LocalServer, "Local launcher overrides packaged server");
            Check(Children(guest).OfType<TextBox>().Any(c => c.Text == "Игрок 2") &&
                Children(guest).OfType<ComboBox>().Single().Text.Contains("Юг"), "Second launcher opens with a distinct name and strategy");
            TextBox Field(Form window, string name) => Children(window).OfType<TextBox>().Single(c => c.Name == name);
            string RoomCode(Form window) => Children(window).OfType<Label>().Single(c => c.Name == "RoomCode").Text;
            Check(form.OnlineAddress == args[1] && !Views().Any(c => c.Name == "ServerAddress"), "Automatic server on launch");
            Click("Этот ПК");
            Check(form.OnlineAddress == MainForm.LocalServer && Button("Этот ПК").Selected, "Offline mode uses loopback");
            Click("Интернет");
            Check(form.OnlineAddress == args[1] && Button("Интернет").Selected, "Internet mode restores configured endpoint");
            Click("Свой адрес");
            Field(form, "ServerAddress").Text = "bad address";
            Click("Создать комнату");
            Check(Has("Введите адрес"), "Malformed server address rejected locally");
            Click("Сбросить");
            Check(form.OnlineAddress == args[1], "Reset restores automatic server");
            GuestButton("Свой адрес").PerformClick();
            Field(guest, "ServerAddress").Text = args[1];
            Field(form, "PlayerName").Text = "Алексей";
            Field(guest, "PlayerName").Text = "Мария";
            var onlineScript = Views().OfType<ScriptEditor>().Single();
            onlineScript.Text = "влево\nвперед(12)";
            var choice = Views().OfType<ArenaCombo>().Single();
            choice.SelectedIndex = 1;
            choice.SelectedIndex = 0;
            Check(onlineScript.Text == "влево\nвперед(12)", "Online draft survives switching algorithms");
            onlineScript.Text = "вперед(2)\nошибка";
            Click("Создать комнату");
            Check(Has("Строка 2") && onlineScript.SelectedText == "ошибка", "Invalid online script selected before connecting");
            onlineScript.Text = "вперед(12)\nвлево\nвперед(12)";
            Click("Создать комнату");
            WaitFor(() => Has("Готов") && Button("Готов").Enabled, "Create room");
            string code = RoomCode(form);
            var spectatorData = Path.Combine(data.FullName, "Spectator");
            using var viewer = new MainForm(spectatorData, args[1])
            {
                ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                Location = new Point(-10000, -10000)
            };
            viewer.Show();
            void ViewerClick(string caption) => Children(viewer).OfType<StyledButton>().Single(b => b.Text == caption).PerformClick();
            ViewerClick("Играть по сети");
            Field(viewer, "PlayerName").Clear();
            Field(viewer, "RoomCode").Text = code;
            ViewerClick("Войти зрителем");
            WaitFor(() => Children(viewer).Any(c => c.Text.Contains("Вы зритель")), "Spectator in lobby");
            Check(!Children(viewer).OfType<StyledButton>().Any(b => b.Text is "Готов" or "Начать матч" or "Настройки матча"),
                "Spectator has no player controls");
            Check(code.Length == 6 && !Button("Начать матч").Enabled, "Host cannot launch alone");
            Check(Views().OfType<ScriptEditor>().Single().ReadOnly, "Strategy locked in the lobby");
            Field(guest, "RoomCode").Text = code + "9";
            GuestButton("Войти").PerformClick();
            Check(Children(guest).Any(c => c.Text.Contains("шестизначный")), "Pasted extra digit is not silently discarded");
            Field(guest, "RoomCode").Text = code;
            Field(guest, "PlayerName").Text = "алексей";
            GuestButton("Войти").PerformClick();
            WaitFor(() => Children(guest).Any(c => c.Text.Contains("уже занято")), "Duplicate name error");
            Field(guest, "PlayerName").Text = "Мария";
            GuestButton("Войти").PerformClick();
            WaitFor(() => Children(guest).Any(c => c.Text == "Готов" && c.Enabled), "Join lobby");
            WaitFor(() => Views().OfType<Label>().Any(l => l.Text.Contains("Мария")), "Guest visible");
            Check(!Children(guest).Any(c => c.Text == "Настройки матча"), "Guest has no settings button");
            Click("Настройки матча");
            Capture("host-settings");
            Views().OfType<CheckBox>().Single().Checked = true;
            Click("Применить");
            WaitFor(() => Children(guest).Any(c => c.Text.Contains("Без лимита")), "Rules received by guest");
            WaitFor(() => Button("Готов").Enabled, "Host settings applied");
            using (var third = new MainForm(data.FullName, args[1]))
            using (var fourth = new MainForm(data.FullName, args[1]))
            {
                foreach (var extra in new[] { third, fourth })
                {
                    extra.ShowInTaskbar = false;
                    extra.StartPosition = FormStartPosition.Manual;
                    extra.Location = new Point(-10000, -10000);
                    extra.Show();
                    void Press(string caption) => Children(extra).OfType<StyledButton>().Single(b => b.Text == caption).PerformClick();
                    Press("Играть по сети");
                    Field(extra, "PlayerName").Text = extra == third ? "Дмитрий" : "Анна";
                    Field(extra, "RoomCode").Text = code;
                    Press("Войти");
                    WaitFor(() => Children(extra).Any(c => c.Text == "Готов" && c.Enabled), "Additional player");
                }
                WaitFor(() => Has("Игроки 4/4"), "Full lobby");
                Capture("lobby-four");
                form.Size = new Size(1320, 820);
                Capture("lobby-wide");
                form.Size = form.MinimumSize;
                third.Close();
                fourth.Close();
                WaitFor(() => Has("Игроки 2/4"), "Two players left");
            }
            GuestButton("Готов").PerformClick();
            Click("Готов");
            WaitFor(() => Button("Начать матч").Enabled, "Both ready");
            Check(!Children(guest).Any(c => c.Text == "Начать матч"), "Guest start hidden");
            Capture("lobby");
            Click("Снять готовность");
            WaitFor(() => Has("готовы 1 из 2"), "Ready revoked");
            Check(!Button("Начать матч").Enabled, "Revoked readiness disables start");
            Click("Готов");
            WaitFor(() => Button("Начать матч").Enabled, "Ready again");
            Click("Начать матч");
            WaitFor(() => Views().OfType<ScoreCard>().Count() == 2, "Live scoreboard");
            WaitFor(() => Children(viewer).OfType<ScoreCard>().Count() == 2, "Spectator receives live board");
            ViewerClick("Отключиться");
            Field(viewer, "RoomCode").Text = code;
            ViewerClick("Войти зрителем");
            WaitFor(() => Children(viewer).OfType<ScoreCard>().Count() == 2, "Spectator rejoins running game");
            Check(Has("Алексей") && Has("Мария") && !Has("Снять готовность"), "Both players appear during live match");
            WaitFor(() => Views().Any(c => c.Text.Contains("ход ") && int.TryParse(c.Text.Split("ход ").Last().Split(' ')[0], out int tick) && tick >= 3), "Live advance");
            Capture("live");
            Click("Главная");
            WaitFor(() => Children(guest).Any(c => c.Text == "Ещё раунд"), "Remote finish");
            WaitFor(() => Children(viewer).Any(c => c.Text.Contains("матч завершён")), "Spectator sees finish");
            Check(!Children(viewer).Any(c => c.Text == "Ещё раунд") &&
                new JsonMatchResultStore(Path.Combine(spectatorData, "Results")).List().Count == 0,
                "Spectator has no rematch and no saved result");
            viewer.Close();
            form.Size = new Size(1320, 820);
            Click("Сетевая игра");
            WaitFor(() => Has("Ещё раунд") && Views().OfType<StyledButton>().Any(b => b.Text == "Результаты"), "Local finish");
            Check(Views().OfType<ScoreCard>().Count() == 2, "Room identity restored on navigation");
            Capture("finish");
            Click("К полю");
            Check(Has("Итог матча"), "Finish card can be hidden");
            Click("Итог матча");
            Click("Результаты");
            Check(Has("Мария") && Has("Алексей"), "Network result via finish button");
            Click("История");
            Check(Views().Count(c => c.Text == "Открыть") == 2, "Two local forms saved one shared result");
            Click("Сетевая игра");
            Click("Ещё раунд");
            WaitFor(() => Has("Готов") && Button("Готов").Enabled, "Rematch lobby");
            GuestButton("Ещё раунд").PerformClick();
            WaitFor(() => Children(guest).Any(c => c.Text == "Готов" && c.Enabled) && Has("Мария"), "Join second lobby");
            Check(RoomCode(guest) == RoomCode(form) && RoomCode(form) != code && Has("готовы 0 из 2"), "Rematch shares one new room");
            GuestButton("Готов").PerformClick();
            Click("Готов");
            WaitFor(() => Button("Начать матч").Enabled, "Ready after rematch");
            Click("Начать матч");
            WaitFor(() => Children(guest).Any(c => c.Text == "Отключиться"), "Guest entered rematch");
            GuestButton("Отключиться").PerformClick();
            WaitFor(() => Has("Матч прерван") && Has("Мария» отключился"), "Disconnect notification");
            WaitFor(() => Children(guest).Any(c => c.Text == "Создать комнату"), "Guest returned to setup");
            Capture("interrupted");
            Click("Ещё раунд");
            WaitFor(() => Has("Готов") && Button("Готов").Enabled, "New lobby after disconnect");
            Field(guest, "RoomCode").Text = RoomCode(form);
            GuestButton("Войти").PerformClick();
            WaitFor(() => Has("Мария") && Children(guest).Any(c => c.Text == "Готов"), "Rejoin after disconnect");
            guest.Close();
            WaitFor(() => guest.IsDisposed && Has("готовы 0 из 1"), "Guest closes form");
            Check(!Has("Мария"), "Closing a lobby window frees the slot");
            Click("Выйти из комнаты");
            WaitFor(() => Views().Any(c => c.Text == "Создать комнату"), "Leave empty lobby");
        }
        Click("Алгоритмы");
        form.Size = form.MinimumSize;
        Capture("library-small");
        var edits = Views().OfType<StyledButton>().Where(b => b.Text == "Изменить").ToArray();
        Check(edits.Length > 0 && edits.All(edit =>
        {
            var row = edit.Parent!.Parent!;
            var labels = Children(row).OfType<Label>().ToArray();
            int left = edit.PointToScreen(Point.Empty).X;
            return labels.Length == 2 && labels.All(label => label.Width > 0 &&
                label.RectangleToScreen(label.ClientRectangle).Right + 12 <= left);
        }), "Algorithm names and descriptions leave space for actions");
        edits[0].PerformClick();
        Click("Проверить");
        Capture("builtin-small");
        var restore = Button("Вернуть оригинал");
        var guide = Views().OfType<VerticalStackPanel>().Single();
        Check(guide.Bottom <= restore.Top && guide.Parent == restore.Parent, "Reference scrolls above restore button");
        Click("Библиотека");
        form.Size = new Size(1320, 820);
        Capture("library");
        Click("Создать алгоритм");
        Capture("editor");
        Views().OfType<TextBox>().Single().Text = "Проверка";
        Views().OfType<ScriptEditor>().Single().Text = "вперед(12)\nвправо\nвперед(8)\nповторить(50)\n    вправо\nконец";
        Click("Сохранить и в турнир");
        Check(Views().OfType<ComboBox>().First().Text.Contains("Проверка"), "Saved script assigned");
        Click("Скорость и лимит");
        form.Size = form.MinimumSize;
        Capture("compact");
        form.Size = new Size(1320, 820);
        Click("Главная");
        Click("Быстрый старт");
        Click("Пауза");
        Check(Has("1 · Осторожный"), "Quick start uses saved settings, not the setup draft");
        Click("Турнир");
        Check(Views().OfType<ComboBox>().First().Text.Contains("Проверка"), "Draft preserved across quick start");
        Click("Запустить матч");
        Click("Пауза");
        Check(Has("1 · Проверка"), "Tournament uses the applied draft");
        Click("Турнир");
        Click("Скорость и лимит");
        Views().OfType<NumericUpDown>().Single(input => input.Maximum == 10000).Value = 50;
        Click("Запустить матч");
        Click("Пауза");
        for (int i = 0; i < 50 && !Has("К полю"); i++) Click("Шаг");
        Check(Has("К полю"), "Configured local match reaches finish");
        Capture("local-finish");
        Views().OfType<StyledButton>().Single(b => b.Text == "Результаты" && !b.IsTab).PerformClick();
        Capture("standings");
        Click("Повтор");
        Check(Views().OfType<ScoreCard>().Count() == 4, "Replay includes all tournament players");
        for (int i = 0; i < 25 && Button("Вперёд").Enabled; i++) Click("Вперёд");
        Capture("replay-match");
        Click("К результатам");
        Click("История матчей");
        Capture("history");
        if (args.Length > 1)
        {
            Click("По сети  1");
            Check(Views().Count(c => c.Text == "Открыть") == 1 && Has("Мария"), "Only network results visible");
            Click("Открыть");
            Check(!Has("Повтор"), "No local replay for an online match");
            Click("История матчей");
        }
        Click("Тренировка  1");
        Check(Views().Count(c => c.Text == "Открыть") == 1 && !Has("Локальный матч"), "Only training results visible");
        Click("Турнир  1");
        Check(Views().Count(c => c.Text == "Открыть") == 1 && Has("Локальный матч"), "Only tournament results visible");
        Click("Открыть");
        Check(Has("Повтор"), "Replay opens from filtered history");
        Click("Главная");
        Capture("recent");
        Check(Has("К результату") && Has("Последний матч"), "Home offers last result");
        // Проверяем реальные изменения состояния окна, располагая тестовую форму за пределами видимой области.
        form.Opacity = 0;
        form.WindowState = FormWindowState.Maximized;
        Application.DoEvents();
        Click("Алгоритмы");
        form.Refresh();
        Check(form.WindowState == FormWindowState.Maximized && Views().OfType<StyledButton>().All(paint.CoversBuffer),
            "Maximized library fully repaints buttons");
        form.WindowState = FormWindowState.Normal;
        form.Location = new Point(-10000, -10000);
        form.ClientSize = new Size(1920, 1017);
        Application.DoEvents();
        for (int pass = 0; pass < 3; pass++)
        {
            Click("Турнир");
            Click("Симуляция");
            Click("Алгоритмы");
            form.Refresh();
        }
        Check(paint.HoverAndLeave(Button("Турнир")), "Sidebar restores its background after hover");
        Check(paint.HoverAndLeave(Button("Создать алгоритм")), "Primary button restores its border after hover");
        Capture("library-desktop");
        Click("Турнир");
        Views().OfType<NumericUpDown>().Single(input => input.Maximum == 4).Value = 2;
        Click("Запустить матч");
        Click("Пауза");
        for (int i = 0; i < 35; i++) Click("Шаг");
        Check(paint.HoverAndLeave(Button("История")), "Tab restores its background after hover");
        Click("Продолжить");
        Check(Has("ТИК 0035") && Views().OfType<ScoreCard>().Count() == 2, "Two-player game at tick 35");
        Capture("match-desktop");
        Click("Пауза");
        Click("Алгоритмы");
        Capture("library-after-game");
        var history = new JsonMatchResultStore(Path.Combine(data.FullName, "Results"));
        var sample = history.List().First(m => m.Mode == "Локальный матч");
        for (int i = 0; i < 21; i++) history.Save(sample with { Id = Guid.NewGuid(), FinishedAt = sample.FinishedAt.AddDays(-i - 1) });
        form.Size = form.MinimumSize;
        Click("История матчей");
        Check(Views().Count(c => c.Text == "Открыть") == 10 && !Button("Назад").Enabled, "History first page bounded");
        Click("Турнир  22");
        Click("Дальше");
        Click("Дальше");
        Check(Views().Count(c => c.Text == "Открыть") == 2 && !Button("Дальше").Enabled, "Last history page");
        Capture("history-pages");
        Views().OfType<StyledButton>().First(c => c.Text == "Открыть").PerformClick();
        Click("Все матчи");
        Check(Has("3 из 3") && Button("Турнир  22").Selected, "Return to filtered history page");
        Click("Тренировка  1");
        Check(!Has("Дальше") && Views().Count(c => c.Text == "Открыть") == 1, "History filter returns to first page");
        if (args.Length > 1)
        {
            Click("Загрузить с сервера");
            WaitFor(() => Has("На сервере"), "History sync");
            Check(!Has("Повторить загрузку"), "History sync succeeds");
        }
        Check(stalePixels.Count == 0, $"Buttons fully repaint reused buffers. Failed captions: {stalePixels.Count} " +
            string.Join(", ", stalePixels.Take(10)));
        Check(layoutIssues.Count == 0, "Button captions fit without decorative glyphs or redundant status " + string.Join(", ", layoutIssues));
        return failed == 0 ? 0 : 1;
    }
}
