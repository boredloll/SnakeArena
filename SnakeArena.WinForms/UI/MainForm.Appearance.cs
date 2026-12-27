using System.Text.Json;
using SnakeArena.Core.Game;
using SnakeArena.WinForms.UI.Controls;

namespace SnakeArena.WinForms.UI;

// Настройки оформления хранят тему, внешний вид змеек и имена локальных участников.
internal sealed class Appearance
{
    public int ThemeIndex { get; set; }
    public SnakeLook[] Looks { get; set; } = Enumerable.Range(0, 5).Select(_ => new SnakeLook()).ToArray();
    public string[] Names { get; set; } = ["", "", "", ""];

    public static Appearance Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return new();
            var data = JsonSerializer.Deserialize<Appearance>(File.ReadAllText(path));
            if (data == null || data.Looks is not { Length: 5 } || data.Names is not { Length: 4 }) return new();
            data.ThemeIndex = Math.Clamp(data.ThemeIndex, 0, 2);
            data.Looks = data.Looks.Select(l => l?.Safe() ?? new SnakeLook()).ToArray();
            data.Names = data.Names.Select(n => n is { Length: <= 18 } ? n.Trim() : "").ToArray();
            return data;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(tmp, JsonSerializer.Serialize(this));
            File.Move(tmp, path, true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
}

// Централизует выбор шрифта и цвета имени при отображении участника.
internal static class Looks
{
    internal static readonly string[] Fonts = ["Segoe UI", "Consolas", "Georgia", "Trebuchet MS"];
    internal static Font FontFor(SnakeLook? look, float size) =>
        new(Fonts[look?.Safe().Typeface ?? 0], size * 96f / 72f, FontStyle.Bold, GraphicsUnit.Pixel);

    internal static Color NickColor(SnakeLook? look, Color fallback) =>
        look?.Safe().Nick is int i && i >= 0 ? ColorTranslator.FromHtml(SnakeLook.Palette[i]) : fallback;

    internal static void Style(Label label, SnakeLook? look, Color fallback, float size)
    {
        label.ForeColor = NickColor(look, fallback);
        int index = look?.Safe().Typeface ?? 0;
        if (label.Tag is int existing && existing == index) return;
        if (label.Tag == null && index == 0) return;
        var old = label.Font;
        label.Font = FontFor(look, size);
        if (label.Tag is int) old.Dispose();
        else label.Disposed += (_, _) => label.Font.Dispose();
        label.Tag = index;
    }
}

public sealed partial class MainForm
{
    private readonly string _appearancePath;
    private Appearance _appearance;

    private Control BuildAppearance()
    {
        var page = Page("Оформление");
        var draft = new Appearance { Names = [.. _appearance.Names], Looks = [.. _appearance.Looks] };
        var card = new CardPanel { Height = 458 };
        PageBody(page).Controls.Add(card);
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 6 };
        for (int i = 0; i < 6; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 6));
        foreach (int height in new[] { 78, 102, 78, 78, 38, 44 })
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        card.Controls.Add(grid);

        void Place(Control control, int column, int row, int span)
        {
            control.Margin = new Padding(column == 0 ? 0 : 8, 0, column + span == 6 ? 0 : 8, 0);
            grid.SetColumnSpan(control, span);
            grid.Controls.Add(control, column, row);
        }
        void Field(string title, Control input, int column, int row, int span)
        {
            var field = new Panel { Dock = DockStyle.Fill };
            var caption = Label(title, 10, FontStyle.Bold, Theme.Muted, 0, 0, 0);
            caption.Dock = DockStyle.Top;
            caption.Height = 28;
            input.Dock = DockStyle.Top;
            field.Controls.AddRange([input, caption]);
            Place(field, column, row, span);
        }
        ComboBox Pick(string title, int column, int row, int span, string[] values)
        {
            var box = new ArenaCombo { AccessibleName = title, DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Theme.SurfaceAlt, ForeColor = Theme.Text };
            StyleDropDown(box);
            box.Items.AddRange(values);
            Field(title, box, column, row, span);
            return box;
        }
        var theme = Pick("Тема интерфейса", 0, 0, 3, ["Полночь", "Океан", "Слива"]);
        theme.SelectedIndex = _appearance.ThemeIndex;
        var slot = Pick("Профиль змейки", 3, 0, 3,
            ["Игрок 1  ·  также тренировка", "Игрок 2", "Игрок 3", "Игрок 4", "Сетевая игра"]);
        var preview = new Panel { Dock = DockStyle.Top, Height = 88, BackColor = Theme.Ink };
        Place(preview, 0, 1, 6);
        var nick = new TextBox { MaxLength = 18, BorderStyle = BorderStyle.None,
            BackColor = Theme.SurfaceAlt, ForeColor = Theme.Text, AccessibleName = "Ник в турнире" };
        var nickFrame = InputFrame(nick, 10);
        nickFrame.Height = 36;
        Field("Ник в турнире", nickFrame, 0, 2, 3);
        string[] colors = ["Мята", "Персик", "Синий", "Сирень", "Золото", "Коралл", "Голубой", "Белый"];
        var body = Pick("Цвет змейки", 3, 2, 3, ["Автоматически", .. colors]);
        var pattern = Pick("Узор", 0, 3, 2, ["Классика", "Полосы", "Кольца"]);
        var ink = Pick("Цвет ника", 2, 3, 2, ["По умолчанию", .. colors]);
        var face = Pick("Шрифт ника", 4, 3, 2, Looks.Fonts);
        var note = Label("Профили применяются с новой игры. Для сети выберите профиль до входа в комнату.",
            9, FontStyle.Regular, Theme.Muted, 0, 0, 0);
        note.Dock = DockStyle.Fill;
        Place(note, 0, 4, 6);
        var save = new StyledButton("Применить", true) { Dock = DockStyle.Fill };
        void Changed() => save.Text = "Применить";
        theme.SelectedIndexChanged += (_, _) => Changed();
        int current = 0;
        bool loading = false;
        void UpdatePreview(object? sender, EventArgs args)
        {
            if (loading) return;
            Changed();
            draft.Looks[current] = new SnakeLook(body.SelectedIndex-1, pattern.SelectedIndex, ink.SelectedIndex-1, face.SelectedIndex);
            if (current < 4) draft.Names[current] = nick.Text.Trim();
            preview.Invalidate();
        }
        void LoadSlot()
        {
            loading = true;
            current = slot.SelectedIndex;
            var look = draft.Looks[current];
            body.SelectedIndex = look.Body+1;
            pattern.SelectedIndex = look.Pattern;
            ink.SelectedIndex = look.Nick+1;
            face.SelectedIndex = look.Typeface;
            nick.Enabled = current < 4;
            nick.PlaceholderText = current < 4 ? "Название алгоритма" : "Задаётся при входе в комнату";
            nick.Text = current < 4 ? draft.Names[current] : "";
            loading = false;
            preview.Invalidate();
        }
        preview.Paint += (_, ev) =>
        {
            var look = draft.Looks[current];
            var color = ColorTranslator.FromHtml(look.BodyHex(SnakeLook.Palette[current % 4]));
            using var brush = new SolidBrush(color);
            for (int i = 0; i < 6; i++)
            {
                int x = 162 - 26*i;
                brush.Color = look.Pattern == 1 && i%2 == 1 ? Theme.Mix(color, Color.White, .5f) : color;
                ev.Graphics.FillRectangle(brush, x, 30, 25, 25);
                if (i == 0 || look.Pattern == 2)
                    ev.Graphics.FillRectangle(Brushes.Black, x + (i == 0 ? 16 : 7), 37, i == 0 ? 5 : 11, i == 0 ? 5 : 11);
            }
            using var font = Looks.FontFor(look, 15);
            var title = current == 4 ? _onlineName : draft.Names[current];
            TextRenderer.DrawText(ev.Graphics, string.IsNullOrWhiteSpace(title) ? slot.Text : title, font,
                new Rectangle(221, 0, Math.Max(1, preview.Width - 245), 88), Looks.NickColor(look, color),
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        slot.SelectedIndexChanged += (_, _) => LoadSlot();
        foreach (var pick in new[] { body, ink, pattern, face }) pick.SelectedIndexChanged += UpdatePreview;
        nick.TextChanged += UpdatePreview;
        slot.SelectedIndex = 0;
        var reset = new StyledButton("Сбросить профиль") { Dock = DockStyle.Fill };
        reset.Click += (_, _) =>
        {
            Changed();
            draft.Looks[current] = new();
            if (current < 4) draft.Names[current] = "";
            LoadSlot();
        };
        var cancel = new StyledButton("Отменить изменения") { Dock = DockStyle.Fill };
        cancel.Click += (_, _) => Navigate("Оформление");
        Place(reset, 0, 5, 2);
        Place(cancel, 2, 5, 2);
        Place(save, 4, 5, 2);
        save.Click += (_, _) =>
        {
            draft.ThemeIndex = theme.SelectedIndex;
            try { draft.Save(_appearancePath); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, ex.Message, "Не удалось сохранить оформление");
                return;
            }
            _appearance = new Appearance { ThemeIndex = draft.ThemeIndex, Names = [.. draft.Names], Looks = [.. draft.Looks] };
            Theme.Apply(draft.ThemeIndex, this);
            save.Text = "Применено";
        };
        return page;
    }
}
