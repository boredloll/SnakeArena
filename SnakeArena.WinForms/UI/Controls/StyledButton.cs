using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace SnakeArena.WinForms.UI.Controls;

internal sealed class StyledButton : Button
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Primary { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected { get; set; }

    public StyledButton(string text, bool primary = false)
    {
        Text = text;
        Primary = primary;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        ForeColor = Theme.Text;
        Font = Theme.Font(10, FontStyle.Bold);
        Height = 42;
        Cursor = Cursors.Hand;
        Margin = new Padding(4);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Background);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(1, 1, Width - 2, Height - 2);
        using var path = new GraphicsPath();
        const int radius = 9;
        path.AddArc(rect.X, rect.Y, radius * 2, radius * 2, 180, 90);
        path.AddArc(rect.Right - radius * 2, rect.Y, radius * 2, radius * 2, 270, 90);
        path.AddArc(rect.Right - radius * 2, rect.Bottom - radius * 2, radius * 2, radius * 2, 0, 90);
        path.AddArc(rect.X, rect.Bottom - radius * 2, radius * 2, radius * 2, 90, 90);
        path.CloseFigure();
        bool nav = TextAlign == ContentAlignment.MiddleLeft;
        bool hover = ClientRectangle.Contains(PointToClient(Cursor.Position));
        var fill = Primary ? (hover ? Color.Aquamarine : Theme.Accent)
            : Selected ? Color.FromArgb(29,63,64)
            : hover ? Theme.Border : nav ? Theme.Sidebar : Theme.SurfaceAlt;
        using var brush = new SolidBrush(fill);
        e.Graphics.FillPath(brush, path);
        if (Focused || Selected)
        {
            using var border = new Pen(Primary ? Color.White : Theme.AccentDark);
            e.Graphics.DrawPath(border, path);
        }
        var color = Primary ? Theme.Background : Selected ? Theme.Accent :
            nav && !hover ? Theme.Muted : Theme.Text;
        string caption = Text;
        if (nav)
        {
            string glyph = Text switch
            {
                "Главная" => "\uE80F", "Тренировка" => "\uE7BE",
                "Сетевая игра" => "\uE716", "Турнир" => "\uE9D9",
                "Алгоритмы" => "\uE943", _ => "\uE81C"
            };
            using var icon = new Font("Segoe MDL2 Assets", 13);
            TextRenderer.DrawText(e.Graphics, glyph, icon, new Rectangle(6,0,36,Height), color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            rect.X += 44;
            rect.Width -= 46;
        }
        TextRenderer.DrawText(e.Graphics, caption, Font, rect, color,
            (nav ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) |
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
}
