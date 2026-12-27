using System.Drawing;

namespace SnakeArena.WinForms.UI;

internal static class Theme
{
    private static readonly int[][] Palettes =
    [
        [0x0b0d1a, 0x101324, 0x181c32, 0x252b48, 0x343c5c, 0xf5f8ff, 0xadb7d4, 0x5cd8b3, 0x1b6959, 0xff6f8d, 0xffcc64, 0xbc99ff, 0x6fc5ff, 0x0c1020, 0x163839],
        [0x071921, 0x0a212d, 0x103040, 0x194459, 0x346174, 0xf1fbff, 0xa8cbd8, 0x67dafa, 0x126782, 0xff8793, 0xffda83, 0xbbaaff, 0x89daff, 0x06151d, 0x145163],
        [0x1c1127, 0x261631, 0x32203e, 0x493052, 0x704a79, 0xfff5fa, 0xd5b9dc, 0xffadd5, 0x8b406e, 0xff8c84, 0xffd384, 0xeeb1ff, 0x96dbff, 0x170c1f, 0x623258]
    ];

    private static Color[] _colors = Colors(0);
    private static Color[] Colors(int index) => Palettes[index]
        .Select(rgb => Color.FromArgb(255, Color.FromArgb(rgb))).ToArray();

    public static Color Background => _colors[0];
    public static Color Sidebar => _colors[1];
    public static Color Surface => _colors[2];
    public static Color SurfaceAlt => _colors[3];
    public static Color Border => _colors[4];
    public static Color Text => _colors[5];
    public static Color Muted => _colors[6];
    public static Color Accent => _colors[7];
    public static Color AccentDark => _colors[8];
    public static Color Danger => _colors[9];
    public static Color Gold => _colors[10];
    public static Color Violet => _colors[11];
    public static Color Sky => _colors[12];
    public static Color Ink => _colors[13];
    public static Color Selected => _colors[14];

    public static void Apply(int index, Control? root = null)
    {
        var old = _colors;
        _colors = Colors(index);
        if (root == null) return;
        Color Swap(Color c)
        {
            int i = Array.IndexOf(old, c);
            return i >= 0 ? _colors[i] : c;
        }
        void RefreshColors(Control control)
        {
            var back = Swap(control.BackColor);
            var fore = Swap(control.ForeColor);
            if (back != control.BackColor) control.BackColor = back;
            if (fore != control.ForeColor) control.ForeColor = fore;
            if (control is Controls.ScriptEditor script) script.RefreshTheme();
            foreach (Control child in control.Controls) RefreshColors(child);
            control.Invalidate();
        }
        RefreshColors(root);
    }

    public static Color Mix(Color a, Color b, float t) =>
        Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr handle, string app, string? id);

    public static void DarkScroll(Control control) =>
        control.HandleCreated += (_, _) => SetWindowTheme(control.Handle, "DarkMode_Explorer", null);

    // Размер шрифта переводится в пиксели, чтобы использовать те же единицы, что и у элементов интерфейса.
    public static Font Font(float size, FontStyle style = FontStyle.Regular) =>
        new("Segoe UI", size * 96f / 72f, style, GraphicsUnit.Pixel);

    public static Font Code(float size) => new("Cascadia Mono", size * 96f / 72f, GraphicsUnit.Pixel);
}
