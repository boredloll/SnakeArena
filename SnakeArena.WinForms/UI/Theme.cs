using System.Drawing;

namespace SnakeArena.WinForms.UI;

internal static class Theme
{
    public static readonly Color Background = Color.FromArgb(11, 13, 26);
    public static readonly Color Sidebar = Color.FromArgb(16, 19, 36);
    public static readonly Color Surface = Color.FromArgb(24, 28, 50);
    public static readonly Color SurfaceAlt = Color.FromArgb(37, 43, 72);
    public static readonly Color Border = Color.FromArgb(52, 60, 92);
    public static readonly Color Text = Color.FromArgb(245, 248, 255);
    public static readonly Color Muted = Color.FromArgb(173, 183, 212);
    public static readonly Color Accent = Color.FromArgb(92, 216, 179);
    public static readonly Color AccentDark = Color.FromArgb(27, 105, 89);
    public static readonly Color Danger = Color.FromArgb(255, 111, 141);
    public static readonly Color Gold = Color.FromArgb(255, 204, 100);
    public static readonly Color Violet = Color.FromArgb(188, 153, 255);
    public static readonly Color Sky = Color.FromArgb(111, 197, 255);
    public static readonly Color Ink = Color.FromArgb(12, 16, 32);
    public static readonly Color Selected = Color.FromArgb(22, 56, 57);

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
