using System.Text.RegularExpressions;
using SnakeArena.Core.Scripting;
using SnakeArena.WinForms.UI.Controls;

namespace SnakeArena.WinForms.UI;

// Каждая карточка хранит исходную строку скрипта вместе с её комментарием.
// Текст основного редактора меняется только после успешного применения правок.
internal sealed class BlockEditor : Form
{
    internal static bool ShowInMenu => false;

    private readonly List<string> lines;
    private readonly Stack<string[]> undo = new();
    private readonly ListBox stack = new() { DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 39,
        BorderStyle = BorderStyle.None, IntegralHeight = false, AllowDrop = true, AccessibleName = "Программа" };
    private readonly Label note = new() { AutoEllipsis = true };
    private readonly NumericUpDown count = new() { Minimum = 1, Maximum = 1000, Value = 3, AccessibleName = "Количество" };
    private readonly NumericUpDown distance = new() { Minimum = 1, Maximum = 8, AccessibleName = "Расстояние" };
    private readonly CheckBox negate = new() { Text = "не" };
    private readonly ComboBox kind = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Тип клетки" };
    private readonly ComboBox side = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Направление" };
    private int[] depths = [];
    private int target = -1;
    private string[]? pending;
    private int moving = -1;
    private Point? origin;
    internal string Source => string.Join(Environment.NewLine, lines.Select((line, i) =>
        undo.Count == 0 || string.IsNullOrWhiteSpace(line) ? line :
        new string(' ', Math.Min(depths[i], 32) * 4) + line.TrimStart()));

    internal static StyledButton ButtonFor(ScriptEditor editor, Action? beforeOpen = null)
    {
        var button = new StyledButton("Блоки");
        button.Click += (_, _) =>
        {
            if (editor.ReadOnly) return;
            beforeOpen?.Invoke();
            using var dialog = new BlockEditor(editor.Text);
            if (dialog.ShowDialog(editor) != DialogResult.OK || editor.IsDisposed || editor.ReadOnly) return;
            if (editor.Text.ReplaceLineEndings() == dialog.Source) return;
            editor.SelectAll();
            editor.SelectedText = dialog.Source;
            editor.Select(0, 0);
            editor.ScrollToCaret();
            editor.Focus();
        };
        return button;
    }

    internal BlockEditor(string source)
    {
        lines = string.IsNullOrWhiteSpace(source) ? [] : source.ReplaceLineEndings("\n").Split('\n').ToList();
        Text = "Алгоритм из блоков";
        Font = Theme.Font(10);
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        ClientSize = new Size(882, 584);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        void Place(Control c, int x, int y, int w, int h)
        {
            c.SetBounds(x, y, w, h);
            if (c is ComboBox or NumericUpDown or ListBox)
            {
                c.BackColor = Theme.Ink;
                c.ForeColor = Theme.Text;
            }
            Controls.Add(c);
        }
        void Caption(string s, int x, int y, int width) =>
            Place(new Label { Text = s, Font = Theme.Font(10, FontStyle.Bold), ForeColor = Theme.Muted }, x, y, width, 25);
        void ActionButton(string text, int x, int y, int w, Action action, bool primary = false)
        {
            var b = new StyledButton(text, primary);
            b.Click += (_, _) => action();
            Place(b, x, y, w, 38);
        }
        void Card(string title, int y, Color fill, Func<string[]> create, int x = 18, int w = 252)
        {
            var b = new Button { Text = title, BackColor = fill, ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Font = Theme.Font(10, FontStyle.Bold) };
            b.FlatAppearance.BorderSize = 0;
            Point? start = null;
            bool dragged = false;
            b.MouseDown += (_, e) => { start = e.Location; dragged = false; };
            b.MouseMove += (_, e) =>
            {
                if (e.Button != MouseButtons.Left || start is not Point p || !Far(p, e.Location)) return;
                start = null;
                dragged = true;
                DragCards(b, create(), -1);
            };
            b.Click += (_, _) => { if (!dragged) Insert(create(), CursorIndex()); dragged = false; };
            Place(b, x, y, w, 35);
        }
        Caption("ДВИЖЕНИЕ И ЦИКЛЫ", 18, 16, 250);
        Place(count, 183, 50, 87, 30);
        Card("Вперёд на", 44, Blue, () => [$"вперед({count.Value})"], 18, 157);
        Card("Влево", 86, Blue, () => ["влево"], 18, 122);
        Card("Вправо", 86, Blue, () => ["вправо"], 148, 122);
        Card("Повторить N раз", 128, Orange, () => [$"повторить({count.Value})", "конец"]);
        Caption("УСЛОВИЕ", 18, 187, 250);
        kind.Items.AddRange(new object[] { "свободно","еда","бонус","змейка","стена","препятствие","пусто","встреча" });
        side.Items.AddRange(new object[] { "спереди","слева","справа" });
        kind.SelectedIndex = side.SelectedIndex = 0;
        kind.SelectedIndexChanged += (_, _) => side.Enabled = distance.Enabled = kind.Text != "встреча";
        Place(negate, 18, 216, 55, 26);
        Place(kind, 77, 216, 193, 28);
        Place(side, 18, 255, 150, 28);
        Place(distance, 181, 255, 89, 28);
        Card("Если … то", 297, Purple, () => [Condition(), "конец"]);
        Card("Если … то / иначе", 340, Purple, () => [Condition(), "иначе", "конец"]);
        ActionButton("Изменить выбранный", 18, 392, 252, Change);
        Place(new Label { Text = "Выберите блок и задайте число или условие.", ForeColor = Theme.Muted },
            18, 441, 252, 44);
        Card("Собирать", 486, Blue, () => ["собирать"], 18, 122);
        Card("Расти", 486, Blue, () => ["расти"], 148, 122);
        Card("Маневрировать", 528, Blue, () => ["маневрировать"]);
        Caption("ПРОГРАММА", 292, 16, 176);
        Place(stack, 292, 46, 570, 366);
        stack.DrawItem += DrawCard;
        stack.MouseDown += (_, e) => origin = e.Button == MouseButtons.Left ? e.Location : null;
        stack.MouseMove += (_, e) =>
        {
            if (origin is not Point p || e.Button != MouseButtons.Left || !Far(p,e.Location)) return;
            origin = null;
            int i = stack.IndexFromPoint(p);
            if (i >= 0 && i < lines.Count)
                DragCards(stack, lines.GetRange(i, SpanAt(lines, i)).ToArray(), i);
        };
        stack.DragEnter += (_, e) =>
        {
            if (pending != null) e.Effect = moving < 0 ? DragDropEffects.Copy : DragDropEffects.Move;
        };
        stack.DragOver += (_, e) =>
        {
            if (pending == null) return;
            e.Effect = moving < 0 ? DragDropEffects.Copy : DragDropEffects.Move;
            Point p = stack.PointToClient(new Point(e.X,e.Y));
            int i = stack.IndexFromPoint(p);
            if (i < 0) i = lines.Count;
            else if (p.Y > stack.GetItemRectangle(i).Top + stack.ItemHeight/2) i++;
            if (p.Y < 12 && stack.TopIndex > 0) stack.TopIndex--;
            if (p.Y > stack.Height - 12 && stack.TopIndex < lines.Count) stack.TopIndex++;
            target = Math.Min(i, lines.Count);
            stack.Invalidate();
        };
        stack.DragLeave += (_, _) => { target = -1; stack.Invalidate(); };
        stack.DragDrop += (_, _) =>
        {
            if (pending == null || target < 0) return;
            if (moving < 0) Insert(pending, target);
            else MoveGroup(moving, target);
        };
        ActionButton("Выше", 292, 425, 90, () => Shift(-1));
        ActionButton("Ниже", 390, 425, 90, () => Shift(1));
        ActionButton("Удалить", 488, 425, 105, DeleteSelection);
        ActionButton("Очистить", 601, 425, 117, () => { Remember(); lines.Clear(); Render(0); });
        ActionButton("Отменить шаг", 726, 425, 136, () =>
        {
            if (!undo.TryPop(out var old)) return;
            lines.Clear(); lines.AddRange(old); Render(lines.Count);
        });
        Place(note, 292, 475, 570, 48);
        ActionButton("Проверить", 292, 528, 148, () => ValidateScript());
        var cancel = new StyledButton("Отмена") { DialogResult = DialogResult.Cancel };
        Place(cancel, 560, 528, 120, 38);
        CancelButton = cancel;
        ActionButton("Применить", 690, 528, 172, () =>
        {
            if (ValidateScript()) DialogResult = DialogResult.OK;
        }, true);
        Render(lines.Count);
    }

    private static readonly Color Blue = Color.FromArgb(39, 93, 172);
    private static readonly Color Orange = Color.FromArgb(158, 79, 20);
    private static readonly Color Purple = Color.FromArgb(109, 65, 165);
    private static bool Far(Point a, Point b) => Math.Abs(a.X-b.X) + Math.Abs(a.Y-b.Y) > 7;
    private void DragCards(Control source, string[] cards, int index)
    {
        pending = cards;
        moving = index;
        try { source.DoDragDrop("SnakeArena.Block", index < 0 ? DragDropEffects.Copy : DragDropEffects.Move); }
        finally { pending = null; target = moving = -1; stack.Invalidate(); }
    }

    private string Condition()
    {
        string test = kind.Text == "встреча" ? kind.Text : $"{kind.Text} {side.Text} {distance.Value}";
        return "если " + (negate.Checked ? "не " : "") + test + " то";
    }
    private static string Op(string s) => s.Split('#', 2)[0].Trim().ToLowerInvariant();
    private static bool Opens(string s) => Regex.IsMatch(s, @"^(повторить\s*\(|если\s+.+\s+то$)");
    // Для открывающей команды находим длину всего блока с учётом вложенности.
    internal static int SpanAt(IReadOnlyList<string> source, int start)
    {
        if (!Opens(Op(source[start]))) return 1;
        int depth = 1;
        for (int i = start + 1; i < source.Count; i++)
        {
            string op = Op(source[i]);
            if (Opens(op)) depth++;
            if (op == "конец" && --depth == 0) return i-start+1;
        }
        return 1;
    }

    private void DrawCard(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index > lines.Count) return;
        var g = e.Graphics;
        using var background = new SolidBrush(Theme.Ink);
        g.FillRectangle(background, e.Bounds);
        bool last = e.Index == lines.Count;
        string line = last ? "+  Добавить в конец" : lines[e.Index].Trim();
        string op = Op(line);
        var box = e.Bounds;
        int indent = last ? 0 : Math.Min(depths[e.Index], 10) * 18;
        box.Inflate(-5, -3);
        box.X += indent;
        box.Width -= indent;
        var fill = last || op.Length == 0 ? Theme.SurfaceAlt :
            op.StartsWith("повторить") || op == "конец" ? Orange :
            op.StartsWith("если") || op == "иначе" ? Purple : Blue;
        using var brush = new SolidBrush(fill);
        g.FillRectangle(brush, box);
        g.FillRectangle(brush, box.X + 16, box.Bottom, 23, 3);
        if (stack.SelectedIndex == e.Index)
        {
            using var outline = new Pen(Theme.Accent, 2);
            g.DrawRectangle(outline, box);
        }
        box.Inflate(-12,0);
        TextRenderer.DrawText(g, line, Font, box, Color.White,
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (target == e.Index)
        {
            using var pen = new Pen(Theme.Gold, 3);
            g.DrawLine(pen, 0, e.Bounds.Top+1, e.Bounds.Right, e.Bounds.Top+1);
        }
    }

    private int CursorIndex() => stack.SelectedIndex < 0 ? lines.Count : stack.SelectedIndex;
    // Перед изменением сохраняем копию строк, к которой можно вернуться командой отмены.
    private void Remember() => undo.Push(lines.ToArray());
    private void Render(int selected)
    {
        stack.BeginUpdate();
        stack.Items.Clear();
        depths = new int[lines.Count];
        int depth = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            string op = Op(lines[i]);
            if (op is "иначе" or "конец") depth = Math.Max(0,depth-1);
            depths[i] = depth;
            if (Opens(op) || op == "иначе") depth++;
            stack.Items.Add(lines[i].Trim());
        }
        stack.Items.Add("Добавить в конец");
        stack.SelectedIndex = Math.Clamp(selected, 0, lines.Count);
        stack.EndUpdate();
        note.ForeColor = Theme.Muted;
        note.Text = "Перетащите блок или нажмите на него для вставки перед выделенной строкой. Внутри цикла выберите «конец».";
    }

    private void Insert(string[] items, int at)
    {
        if (items.Length > 0 && items[0].StartsWith("повторить") && count.Value > 100)
        {
            note.ForeColor = Theme.Danger;
            note.Text = "Цикл допускает от 1 до 100 повторов.";
            return;
        }
        Remember();
        lines.InsertRange(at, items);
        Render(at+1);
    }
    // Блок и его вложенные команды перемещаются как одна группа.
    private void MoveGroup(int from, int to)
    {
        int length = SpanAt(lines, from);
        if (to >= from && to <= from+length) return;
        Remember();
        var group = lines.GetRange(from,length);
        lines.RemoveRange(from,length);
        if (to > from) to -= length;
        lines.InsertRange(to,group);
        Render(to);
    }
    private void Shift(int delta)
    {
        int i = CursorIndex();
        if (i >= lines.Count) return;
        MoveGroup(i, Math.Clamp(delta < 0 ? i-1 : i+SpanAt(lines,i)+1, 0, lines.Count));
    }
    private void DeleteSelection()
    {
        int i = CursorIndex();
        if (i >= lines.Count) return;
        Remember();
        lines.RemoveRange(i, SpanAt(lines,i));
        Render(i);
    }
    private void Change()
    {
        int i = CursorIndex();
        if (i >= lines.Count) return;
        string op = Op(lines[i]);
        string? replacement = op.StartsWith("повторить") ? $"повторить({count.Value})" :
            op.StartsWith("вперед") || op.StartsWith("вперёд") ? $"вперед({count.Value})" :
            op.StartsWith("если") && Opens(op) ? Condition() : null;
        if (replacement == null) { note.Text = "Выберите «вперёд», «повторить» или «если … то»."; return; }
        Remember();
        int comment = lines[i].IndexOf('#');
        lines[i] = replacement + (comment < 0 ? "" : " " + lines[i][comment..]);
        Render(i);
    }
    private bool ValidateScript()
    {
        var error = new ScriptParser().Parse(Source).Diagnostics.FirstOrDefault();
        if (error != null)
        {
            stack.SelectedIndex = Math.Clamp(error.Line-1, 0, lines.Count);
            note.ForeColor = Theme.Danger;
            note.Text = error.ToString();
            return false;
        }
        note.ForeColor = Theme.Accent;
        note.Text = "Ошибок нет. Нажмите «Применить», чтобы вернуть программу в редактор.";
        return true;
    }
}
