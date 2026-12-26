using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace SnakeArena.WinForms.UI.Controls;

internal sealed class StyledButton : Button
{
    private bool _hover, _selected;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Primary { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsTab { get; init; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected
    {
        get => _selected;
        set { if (_selected != value) { _selected = value; Invalidate(); } }
    }

    public StyledButton(string text, bool primary = false)
    {
        Text = text;
        Primary = primary;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Theme.Background;
        SetStyle(ControlStyles.Opaque, true);
        ForeColor = Theme.Text;
        Font = Theme.Font(10, FontStyle.Bold);
        Height = 42;
        Cursor = Cursors.Hand;
        Margin = new Padding(4);
        DoubleBuffered = ResizeRedraw = true;
        UseMnemonic = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        // ButtonBase повторно использует графический буфер. При каждой отрисовке обновляем всю область кнопки,
        // включая фон за пределами скруглённого прямоугольника.
        var g = e.Graphics;
        var background = Parent?.BackColor ?? Theme.Background;
        using var brush = new SolidBrush(Color.FromArgb(255, background));
        g.FillRectangle(brush, ClientRectangle);
        if (Width < 8 || Height < 8) return;

        bool nav = TextAlign == ContentAlignment.MiddleLeft;
        bool hover = Enabled && _hover;
        bool focus = Focused && ShowFocusCues;
        var bounds = new Rectangle(1, 1, Width - 2, Height - 2);
        int diameter = Math.Min(18, Math.Min(bounds.Width, bounds.Height));
        using var shape = new GraphicsPath();
        shape.AddRoundedRectangle(bounds, new Size(diameter, diameter));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        brush.Color = !Enabled ? Theme.Mix(Theme.Surface, Theme.SurfaceAlt, .35f)
            : Primary ? (hover ? Color.Aquamarine : Theme.Accent)
            : Selected ? Theme.Selected : hover ? Theme.Border : nav ? Theme.Sidebar : Theme.SurfaceAlt;
        g.FillPath(brush, shape);
        if (focus || Selected || (!nav && !Primary))
        {
            using var edge = new Pen(focus ? Theme.Text : Selected ? Theme.AccentDark : Theme.Border);
            g.DrawPath(edge, shape);
        }
        if (nav)
        {
            if (Selected)
            {
                brush.Color = Theme.Accent;
                g.FillRectangle(brush, 2, Height / 2 - 9, 3, 18);
            }
            bounds.Inflate(-15, 0);
        }
        var ink = !Enabled ? Theme.Muted : Primary ? Theme.Background : Selected ? Theme.Accent :
            nav && !hover ? Theme.Muted : Theme.Text;
        TextRenderer.DrawText(g, Text, Font, bounds, ink,
            (nav ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) |
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
            TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
}
