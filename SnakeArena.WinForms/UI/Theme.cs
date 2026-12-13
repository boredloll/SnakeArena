using System.Drawing;

namespace SnakeArena.WinForms.UI;

internal static class Theme
{
    public static readonly Color Background = Color.FromArgb(12, 12, 25);
    public static readonly Color Sidebar = Color.FromArgb(18, 18, 36);
    public static readonly Color Surface = Color.FromArgb(26, 26, 48);
    public static readonly Color SurfaceAlt = Color.FromArgb(40, 40, 69);
    public static readonly Color Border = Color.FromArgb(61, 61, 94);
    public static readonly Color Text = Color.FromArgb(248, 248, 255);
    public static readonly Color Muted = Color.FromArgb(178, 179, 207);
    public static readonly Color Accent = Color.FromArgb(61, 244, 179);
    public static readonly Color AccentDark = Color.FromArgb(26, 95, 89);
    public static readonly Color Danger = Color.FromArgb(255, 77, 120);
    public static readonly Color Gold = Color.FromArgb(255, 202, 97);

    public static readonly Color Violet = Color.FromArgb(188, 148, 255);

    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr handle, string app, string? id);

    public static void DarkScroll(Control control) =>
        control.HandleCreated += (_, _) => SetWindowTheme(control.Handle, "DarkMode_Explorer", null);

    public static Font Font(float size, FontStyle style = FontStyle.Regular) =>
        new("Segoe UI", size, style, GraphicsUnit.Point);
}
