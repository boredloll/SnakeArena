namespace SnakeArena.WinForms.UI.Controls;

internal sealed class VerticalStackPanel : Panel
{
    private bool _arranging;

    public VerticalStackPanel()
    {
        Dock = DockStyle.Fill;
        AutoScroll = true;
        BackColor = Theme.Background;
    }

    protected override void OnControlAdded(ControlEventArgs e)
    {
        if (e.Control is not null) e.Control.Dock = DockStyle.None;
        base.OnControlAdded(e);
        ArrangeChildren();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ArrangeChildren();
    }

    private void ArrangeChildren()
    {
        if (_arranging) return;
        _arranging = true;
        try
        {
            int y = 4;
            int width = Math.Max(450, ClientSize.Width - 72);
            foreach (Control child in Controls)
            {
                child.Location = new Point(28, y);
                child.Width = width;
                y += child.Height + 14;
            }
            AutoScrollMinSize = new Size(0, y + 24);
        }
        finally { _arranging = false; }
    }
}
