using System.Drawing.Drawing2D;

namespace SnakeArena.WinForms.UI.Controls;

internal sealed class CardPanel : Panel
{
    public CardPanel()
    {
        Theme.DarkScroll(this);
        BackColor = Theme.Surface;
        Padding = new Padding(20);
        Margin = new Padding(0, 0, 14, 14);
        DoubleBuffered = ResizeRedraw = true;
    }

    // Скругляем рамку, закрашивая область за её пределами цветом родительского элемента.
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Theme.Border);
        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = new GraphicsPath();
        const int r = 14;
        path.AddArc(rect.X, rect.Y, r * 2, r * 2, 180, 90);
        path.AddArc(rect.Right - r * 2, rect.Y, r * 2, r * 2, 270, 90);
        path.AddArc(rect.Right - r * 2, rect.Bottom - r * 2, r * 2, r * 2, 0, 90);
        path.AddArc(rect.X, rect.Bottom - r * 2, r * 2, r * 2, 90, 90);
        path.CloseFigure();
        using var outside = new Region(ClientRectangle);
        outside.Exclude(path);
        using var background = new SolidBrush(Parent?.BackColor ?? Theme.Background);
        e.Graphics.FillRegion(background, outside);
        e.Graphics.DrawPath(pen, path);
        base.OnPaint(e);
    }
}
