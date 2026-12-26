namespace SnakeArena.WinForms.UI.Controls;

// Стандартный Label добавляет слева отступ в зависимости от размера шрифта. Своя отрисовка выравнивает текст по сетке.
internal sealed class GridLabel : Label
{
    protected override void OnPaint(PaintEventArgs e)
    {
        var bounds = new Rectangle(Padding.Left, Padding.Top,
            Width - Padding.Horizontal, Height - Padding.Vertical);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
            TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsClipping;
        if (TextAlign == ContentAlignment.TopLeft && bounds.Height >= Font.Height * 2)
            flags |= TextFormatFlags.WordBreak;
        else
            flags |= TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        if (TextAlign == ContentAlignment.MiddleRight) flags |= TextFormatFlags.Right;
        if (TextAlign == ContentAlignment.MiddleCenter) flags |= TextFormatFlags.HorizontalCenter;
        TextRenderer.DrawText(e.Graphics, Text, Font, bounds, ForeColor, flags);
    }
}
