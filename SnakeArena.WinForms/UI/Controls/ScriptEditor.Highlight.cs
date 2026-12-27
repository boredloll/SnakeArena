using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace SnakeArena.WinForms.UI.Controls;

internal sealed partial class ScriptEditor
{
    private static readonly Regex Tokens = new(@"#[^\n]*|\b(?:впер[её]д|влево|вправо|собирать|расти|маневрировать|если|иначе|то|конец|повторить|и|или|не|бонус|еда|стена|препятствие|пусто|свободно|змейка|встреча|\d+)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private string? _paintedText;
    private bool _coloring;
    private bool _supported = true;
    private MarginNumbers? _numbers;
    internal int MarkerLine { get; private set; }
    internal bool IsError { get; private set; }

    [System.Diagnostics.CodeAnalysis.AllowNull]
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public override string Text
    {
        get => base.Text;
        set
        {
            // При загрузке целого документа форматирование сбрасывается даже на строках с прежним текстом.
            _paintedText = null;
            base.Text = value;
            if (Created) Highlight();
        }
    }

    internal void RefreshTheme()
    {
        _paintedText = null;
        if (Created) Highlight();
    }

    internal Control CreateNumbers() => _numbers = new MarginNumbers(this);

    internal void MarkLine(int line, bool error = false)
    {
        if (MarkerLine == line && IsError == error) return;
        MarkerLine = line;
        IsError = error;
        _numbers?.Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _paintedText = null;
        _supported = true;
    }

    protected override void OnCreateControl()
    {
        base.OnCreateControl();
        _paintedText = null;
        Highlight();
    }

    protected override void OnTextChanged(EventArgs e)
    {
        if (_coloring) return;
        MarkLine(0);
        base.OnTextChanged(e);
        _numbers?.Invalidate();
        if (Created && Visible) Highlight();
    }

    protected override void OnVScroll(EventArgs e)
    {
        base.OnVScroll(e);
        _numbers?.Invalidate();
    }

    protected override void OnSelectionChanged(EventArgs e)
    {
        base.OnSelectionChanged(e);
        _numbers?.Invalidate();
    }

    private static Color TokenColor(string token) => token.ToLowerInvariant() switch
    {
        "вперед" or "вперёд" or "влево" or "вправо" or "собирать" or "расти" or "маневрировать" => Theme.Accent,
        "если" or "иначе" or "то" or "конец" or "повторить" or "и" or "или" or "не" => Theme.Violet,
        _ when token[0] == '#' => Color.FromArgb(141, 156, 188),
        _ when char.IsDigit(token[0]) => Theme.Gold,
        _ => Theme.Sky
    };

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr GetOleInterface(IntPtr handle, int message, IntPtr unused, out IntPtr ole);

    // Через текстовую модель RichEdit окрашиваем отдельные диапазоны, сохраняя выделение пользователя.
    // Подсветка не записывается в историю отмены. Команда отмены применяется к правке текста.
    internal void Highlight()
    {
        if (!_supported || _coloring || !IsHandleCreated) return;
        var source = Text;
        if (source == _paintedText) return;
        var old = _paintedText ?? "";
        int start = 0, end = source.Length, previous = old.Length;
        while (start < end && start < previous && old[start] == source[start]) start++;
        while (end > start && previous > start && source[end - 1] == old[previous - 1]) { end--; previous--; }
        start = LineStart(source, start);
        int newline = source.IndexOf('\n', end);
        end = newline == -1 ? source.Length : newline;
        _paintedText = source;
        if (end <= start) return;
        const int EmGetOleInterface = 0x043C, Suspend = -9999995, Resume = -9999994;
        if (GetOleInterface(Handle, EmGetOleInterface, IntPtr.Zero, out var ole) == IntPtr.Zero || ole == IntPtr.Zero) return;
        _coloring = true;
        bool readOnly = ReadOnly;
        try
        {
            // Для подсветки временно снимаем режим чтения. Перед возвратом в цикл сообщений восстанавливаем его.
            if (readOnly) ReadOnly = false;
            dynamic document = Marshal.GetObjectForIUnknown(ole);
            document.Freeze();
            try
            {
                document.Undo(Suspend);
                try
                {
                    document.Range(start, end).Font.ForeColor = ColorTranslator.ToOle(ForeColor);
                    if (end - start <= 20000)
                    {
                        foreach (Match token in Tokens.Matches(source[start..end]))
                        {
                            int pos = start + token.Index;
                            document.Range(pos, pos + token.Length).Font.ForeColor = ColorTranslator.ToOle(TokenColor(token.Value));
                        }
                    }
                }
                finally { document.Undo(Resume); }
            }
            finally { document.Unfreeze(); }
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            _supported = false;
            System.Diagnostics.Trace.TraceWarning("Подсветка недоступна: {0}", ex.Message);
        }
        finally
        {
            Marshal.Release(ole);
            _coloring = false;
            if (readOnly) ReadOnly = true;
        }
    }

    private sealed class MarginNumbers : Control
    {
        private readonly ScriptEditor _editor;

        public MarginNumbers(ScriptEditor editor)
        {
            _editor = editor;
            Dock = DockStyle.Left;
            Width = 42;
            BackColor = editor.BackColor;
            DoubleBuffered = true;
            TabStop = false;
            AccessibleName = "Номера строк";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!_editor.IsHandleCreated || _editor.IsDisposed) return;
            var g = e.Graphics;
            using var rule = new Pen(Theme.Border);
            g.DrawLine(rule, Width - 9, 0, Width - 9, Height);
            int caret = _editor.GetLineFromCharIndex(_editor.SelectionStart);
            int first = _editor.GetLineFromCharIndex(_editor.GetCharIndexFromPosition(Point.Empty));
            for (int i = first; i <= first + Height / 8 + 1; i++)
            {
                int index = _editor.GetFirstCharIndexFromLine(i);
                if (index < 0) break;
                int y = _editor.GetPositionFromCharIndex(index).Y;
                if (y >= Height) break;
                bool marked = _editor.MarkerLine == i + 1;
                Color ink = marked ? (_editor.IsError ? Theme.Danger : Theme.Accent) :
                    i == caret && _editor.Focused ? Theme.Text : Color.FromArgb(131, 146, 180);
                if (marked)
                {
                    using var marker = new SolidBrush(ink);
                    g.FillRectangle(marker, 0, y + 2, 3, _editor.Font.Height - 3);
                }
                TextRenderer.DrawText(g, (i + 1).ToString(), _editor.Font,
                    new Rectangle(2, y, Width - 17, _editor.Font.Height), ink,
                    TextFormatFlags.NoPadding | TextFormatFlags.Right | TextFormatFlags.SingleLine);
            }
        }
    }
}
