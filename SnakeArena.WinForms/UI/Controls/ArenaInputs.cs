namespace SnakeArena.WinForms.UI.Controls;

internal sealed class ArenaCombo : ComboBox
{
    public ArenaCombo() => FlatStyle = FlatStyle.Flat;

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        // Учитываем отрисовку вне экрана через WM_PRINT и WM_PRINTCLIENT.
        bool printing = m.Msg is 0x0317 or 0x0318 && m.WParam != IntPtr.Zero;
        if ((!printing && m.Msg != 0x000F) || !IsHandleCreated) return;
        using var g = printing ? Graphics.FromHdc(m.WParam) : CreateGraphics();
        using var fill = new SolidBrush(Theme.SurfaceAlt);
        using var pen = new Pen(Focused ? Theme.Accent : Theme.Border, 3);
        int x = Width - 14, y = Height / 2;
        g.FillRectangle(fill, Width - 24, 0, 24, Height);
        g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        pen.Color = Enabled ? Theme.Accent : Theme.Muted;
        pen.Width = 2;
        g.DrawLines(pen, new Point[] { new(x-4,y-2), new(x,y+2), new(x+4,y-2) });
    }
}

internal sealed class ArenaNumber : NumericUpDown
{
    public ArenaNumber()
    {
        var arrows = Controls.Cast<Control>().First(c => c is not TextBox);
        arrows.Paint += (_, e) =>
        {
            using var brush = new SolidBrush(Theme.SurfaceAlt);
            e.Graphics.FillRectangle(brush, arrows.ClientRectangle);
            using var pen = new Pen(Theme.Accent, 2);
            int x = arrows.Width / 2;
            foreach (int d in new[] { -1, 1 })
            {
                int y = arrows.Height / 2 + d * arrows.Height / 4;
                e.Graphics.DrawLines(pen, new Point[] { new(x-4,y-d), new(x,y+2*d), new(x+4,y-d) });
            }
        };
    }
}
