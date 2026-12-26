namespace SnakeArena.WinForms.UI.Controls;

internal sealed class ReplaySlider : Control
{
    private int _position;
    private const int PaddingX = 12;
    internal int Last { get; }
    internal event Action<int>? Seek;

    internal ReplaySlider(int last)
    {
        Last = last;
        Cursor = Cursors.Hand;
        Dock = DockStyle.Fill;
        DoubleBuffered = ResizeRedraw = true;
        TabStop = true;
        AccessibleRole = AccessibleRole.Slider;
        AccessibleName = "Позиция повтора";
    }

    internal void UpdatePosition(int value)
    {
        _position = Math.Clamp(value, 0, Last);
        Invalidate();
    }

    // Положение указателя на шкале преобразуется в индекс сохранённого кадра.
    private void SeekTo(int x)
    {
        double ratio = (x - PaddingX) / (double)Math.Max(1, Width - 2 * PaddingX);
        Seek?.Invoke((int)Math.Round(Math.Clamp(ratio, 0, 1) * Last));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        Capture = true;
        SeekTo(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Capture && e.Button == MouseButtons.Left) SeekTo(e.X);
    }

    internal bool SeekByKey(Keys key)
    {
        int? target = key switch
        {
            Keys.Left => _position - 1, Keys.Right => _position + 1,
            Keys.Home => 0, Keys.End => Last, _ => null
        };
        if (!target.HasValue) return false;
        Seek?.Invoke(Math.Clamp(target.Value, 0, Last));
        return true;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int range = Math.Max(1, Width - 2 * PaddingX);
        int x = PaddingX + range * _position / Math.Max(1, Last);
        int y = Height / 2;
        using var brush = new SolidBrush(Theme.Border);
        g.FillRectangle(brush, PaddingX, y - 2, range, 5);
        brush.Color = Theme.Accent;
        g.FillRectangle(brush, PaddingX, y - 2, x - PaddingX, 5);
        int count = Math.Min(Last, 10);
        for (int i = 0; i <= count && count > 0; i++)
        {
            int dx = PaddingX + i * range / count;
            brush.Color = dx <= x ? Theme.Accent : Theme.Muted;
            g.FillRectangle(brush, dx - 1, y - 4, 2, 9);
        }
        brush.Color = Focused ? Theme.Text : Theme.Accent;
        g.FillRectangle(brush, x - 5, y - 9, 11, 19);
        brush.Color = Theme.Ink;
        g.FillRectangle(brush, x - 1, y - 5, 3, 11);
    }
}
