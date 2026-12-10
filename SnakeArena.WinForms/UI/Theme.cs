using System.Drawing;

namespace SnakeArena.WinForms.UI;

internal static class Theme
{
    public static readonly Color Background = Color.FromArgb(13, 18, 31);
    public static readonly Color Sidebar = Color.FromArgb(17, 24, 40);
    public static readonly Color Surface = Color.FromArgb(25, 34, 53);
    public static readonly Color SurfaceAlt = Color.FromArgb(32, 43, 65);
    public static readonly Color Border = Color.FromArgb(45, 58, 78);
    public static readonly Color Text = Color.FromArgb(238, 244, 251);
    public static readonly Color Muted = Color.FromArgb(149, 166, 189);
    public static readonly Color Accent = Color.FromArgb(79, 216, 176);
    public static readonly Color AccentDark = Color.FromArgb(26, 101, 86);
    public static readonly Color Danger = Color.FromArgb(245, 110, 119);
    public static readonly Color Gold = Color.FromArgb(251, 199, 89);

    public static Font Font(float size, FontStyle style = FontStyle.Regular) =>
        new("Segoe UI", size, style, GraphicsUnit.Point);
}
