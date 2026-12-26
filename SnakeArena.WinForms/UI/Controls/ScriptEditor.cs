using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace SnakeArena.WinForms.UI.Controls;

internal sealed partial class ScriptEditor : RichTextBox
{
    private const int Step = 4;
    private static readonly Regex Opener = new(
        @"^(повторить\s*\(\s*\d+\s*\)|если\s+.+\s+то)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public ScriptEditor()
    {
        AcceptsTab = true;
        WordWrap = false;
        DetectUrls = false;
        BorderStyle = BorderStyle.None;
        ScrollBars = RichTextBoxScrollBars.Both;
    }

    private static string Command(string line) => line.Split('#', 2)[0].Trim().ToLowerInvariant();
    private static bool Closes(string command) => command is "иначе" or "конец";

    private static int NextDepth(int depth, string command)
    {
        if (command == "конец") return Math.Max(0, depth - 1);
        return Opener.IsMatch(command) ? depth + 1 : depth;
    }

    private static int DepthBefore(string text, int start)
    {
        int depth = 0;
        foreach (string line in text[..start].Split('\n'))
            depth = NextDepth(depth, Command(line));
        return depth;
    }

    private static int LineStart(string text, int pos) =>
        pos == 0 ? 0 : text.LastIndexOf('\n', pos - 1) + 1;

    private static string Spaces(int depth) => new(' ', Math.Max(0, depth) * Step);

    // Замена через EM_REPLACESEL с включённой отменой позволяет отменить правку отступа.
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr undo, string text);

    private void Replace(int start, int end, string value)
    {
        Select(start, end - start);
        SendMessage(Handle, 0x00C2, (IntPtr)1, value);
        ScrollToCaret();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (ReadOnly) return base.ProcessCmdKey(ref msg, keyData);
        switch (keyData)
        {
            case Keys.Enter:
                NewLine();
                return true;
            case Keys.Tab:
            case Keys.Shift | Keys.Tab:
                Indent(keyData == Keys.Tab);
                return true;
            case Keys.Back when SelectionLength == 0 && SelectionStart > 0:
                int pos = SelectionStart;
                var text = Text;
                int start = LineStart(text, pos);
                if (pos > start && string.IsNullOrWhiteSpace(text[start..pos]))
                {
                    Replace(start + (pos - start - 1) / Step * Step, pos, "");
                    return true;
                }
                break;
            case Keys.Control | Keys.Shift | Keys.F:
                FormatScript();
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (ReadOnly || e.Handled || SelectionLength != 0 ||
            char.ToLowerInvariant(e.KeyChar) is not ('ц' or 'е')) return;

        int pos = SelectionStart;
        var text = Text;
        int start = LineStart(text, pos);
        string line = text[start..pos] + e.KeyChar;
        if (!Closes(line.Trim().ToLowerInvariant())) return;
        string aligned = Spaces(DepthBefore(text, start) - 1) + line.TrimStart();
        if (aligned == line) return;
        Replace(start, pos, aligned);
        e.Handled = true;
    }

    private void NewLine()
    {
        string text = Text;
        int pos = SelectionStart;
        int end = pos + SelectionLength;
        int start = LineStart(text, pos);
        string prefix = text[start..pos];
        string command = Command(prefix);
        int depth = DepthBefore(text, start);
        string indent = Spaces(NextDepth(depth, command));
        while (end < text.Length && text[end] is ' ' or '\t') end++;
        int nextBreak = text.IndexOf('\n', end);
        string suffix = text[end..(nextBreak < 0 ? text.Length : nextBreak)];
        if (Closes(Command(suffix))) indent = Spaces(NextDepth(depth, command) - 1);
        if (Closes(command))
            Replace(start, end, Spaces(depth - 1) + prefix.TrimStart() + "\n" + indent);
        else
            Replace(pos, end, "\n" + indent);
    }

    private static string Dedent(string line)
    {
        if (line.StartsWith('\t')) return line[1..];
        int count = 0;
        while (count < Step && count < line.Length && line[count] == ' ') count++;
        return line[count..];
    }

    private void Indent(bool add)
    {
        string text = Text;
        int pos = SelectionStart;
        int start = LineStart(text, pos);
        if (SelectionLength == 0)
        {
            if (add) Replace(pos, pos, new string(' ', Step - (pos - start) % Step));
            else
            {
                int removed = text.Length - start - Dedent(text[start..]).Length;
                if (removed == 0) return;
                Replace(start, start + removed, "");
                Select(Math.Max(start, pos - removed), 0);
            }
            return;
        }

        int end = pos + SelectionLength;
        if (text[end - 1] == '\n') end--;
        int last = text.IndexOf('\n', end);
        if (last < 0) last = text.Length;
        var lines = text[start..last].Split('\n');
        string block = string.Join("\n", lines.Select(line => add ? Spaces(1) + line : Dedent(line)));
        Replace(start, last, block);
        Select(start, block.Length);
    }

    private void FormatScript()
    {
        string text = Text;
        int pos = SelectionStart;
        int lineStart = LineStart(text, pos);
        int depth = 0, offset = 0, caret = 0;
        var lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string original = lines[i];
            string body = original.TrimStart();
            string command = Command(body);
            string indent = body.Length == 0 ? "" : Spaces(Closes(command) ? depth - 1 : depth);
            lines[i] = indent + body;
            if (offset == lineStart)
                caret += indent.Length + Math.Max(0, pos - offset - (original.Length - body.Length));
            else if (offset < lineStart) caret += lines[i].Length + 1;
            offset += original.Length + 1;
            depth = NextDepth(depth, command);
        }
        string formatted = string.Join("\n", lines);
        if (formatted == text) return;
        Replace(0, text.Length, formatted);
        Select(caret, 0);
        ScrollToCaret();
    }
}
