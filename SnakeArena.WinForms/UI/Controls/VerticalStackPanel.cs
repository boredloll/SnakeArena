namespace SnakeArena.WinForms.UI.Controls;

internal sealed class VerticalStackPanel : Panel
{
    private bool _arranging;

    private readonly int _inset;

    public VerticalStackPanel(int inset = 28)
    {
        _inset = inset;
        Dock = DockStyle.Fill;
        AutoScroll = true;
        Theme.DarkScroll(this);
        BackColor = Theme.Background;
    }

    protected override void OnControlAdded(ControlEventArgs e)
    {
        if (e.Control is not null) e.Control.Dock = DockStyle.None;
        base.OnControlAdded(e);
        ArrangeChildren();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        ArrangeChildren();
        base.OnLayout(e);
        ArrangeChildren();
    }

    // Располагает видимые элементы сверху вниз и пересчитывает их ширину при изменении панели.
    private void ArrangeChildren()
    {
        if (_arranging) return;
        _arranging = true;
        try
        {
            int y = AutoScrollPosition.Y;
            int contentHeight = Controls.Cast<Control>().Where(child => child.Visible).Sum(child => child.Height + 12);
            int gutter = contentHeight > Height ? SystemInformation.VerticalScrollBarWidth + 4 : 0;
            int width = Math.Max(1, Width - 2 * _inset - gutter);
            foreach (Control child in Controls)
            {
                if (!child.Visible) continue;
                child.Location = new Point(_inset, y);
                child.Width = width;
                y += child.Height + 12;
            }
            AutoScrollMinSize = new Size(0, contentHeight);
        }
        finally { _arranging = false; }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible) PerformLayout();
    }
}
