using System.Drawing.Drawing2D;
using SnakeArena.Core.Game;

namespace SnakeArena.WinForms.UI.Controls;

internal sealed class ScoreCard : Control
{
    private Color _color;
    private SnakeLook? _look;
    private bool _alive;
    private string _stats = "", _status = "";

    internal ScoreCard()
    {
        Dock = DockStyle.Fill;
        Margin = new Padding(0, 4, 0, 4);
        BackColor = Theme.Surface;
        DoubleBuffered = ResizeRedraw = true;
        AccessibleRole = AccessibleRole.StaticText;
    }

    internal void UpdatePlayer(SnakeSnapshot player, bool showAlgorithm)
    {
        string status = !player.IsActive ? player.EliminationReason : showAlgorithm ? player.AlgorithmName : "";
        string stats = $"Очки {player.Score}    ·    Длина {player.Length}";
        var color = ColorTranslator.FromHtml(player.ColorHex);
        if (_look == player.Look && _color == color && _alive == player.IsActive && Text == player.Name && _stats == stats && _status == status) return;
        _look = player.Look;
        _color = color;
        _alive = player.IsActive;
        Text = player.Name;
        _stats = stats;
        _status = status;
        AccessibleName = $"{Text}. {_stats}. {_status}";
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Height < 28 || Width < 60) return;
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color accent = _alive ? _color : Theme.Muted;
        using var shape = new GraphicsPath();
        shape.AddRoundedRectangle(new Rectangle(1, 1, Width - 3, Height - 3), new Size(11, 11));
        using var fill = new SolidBrush(Theme.Mix(Theme.Surface, accent, _alive ? .08f : .03f));
        using var edge = new Pen(Theme.Mix(Theme.Surface, accent, .24f));
        g.FillPath(fill, shape);
        g.DrawPath(edge, shape);
        int offset = Math.Max(3, (Height - (_status.Length == 0 ? 46 : 68)) / 2);
        int x = 14;
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        using var title = Looks.FontFor(_look, 10.5f);
        using var body = Theme.Font(9.5f);
        using var note = Theme.Font(9);
        TextRenderer.DrawText(g, Text, title, new Rectangle(x, offset, Width - x - 8, 24), Looks.NickColor(_look, accent),
            flags | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, _stats, body, new Rectangle(x, offset + 24, Width - x - 8, 20), Theme.Text, flags);
        if (_status.Length == 0) return;
        int y = offset + 45;
        TextRenderer.DrawText(g, _status, note, new Rectangle(x, y, Width - x - 8, Height - y - 2),
            _alive ? Theme.Muted : Theme.Danger, flags | TextFormatFlags.WordBreak);
    }
}

// Шкала показывает пройденные тики относительно лимита. При нулевом лимите шкала остаётся пустой.
internal sealed class RoundProgress : Control
{
    private int _limit, _tick;

    internal RoundProgress()
    {
        DoubleBuffered = ResizeRedraw = true;
        Dock = DockStyle.Fill;
        Margin = new Padding(6, 10, 4, 13);
    }

    internal void SetTick(int tick, int limit)
    {
        _tick = tick;
        _limit = limit;
        Text = $"ТИК {tick:0000}";
        AccessibleName = $"Тик {tick} из {limit}";
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var label = Theme.Font(10.5f, FontStyle.Bold);
        using var note = Theme.Font(9.5f);
        using var brush = new SolidBrush(Theme.Border);
        var bounds = new Rectangle(0, 0, Width, Height - 11);
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        TextRenderer.DrawText(e.Graphics, Text, label, bounds, Theme.Accent, flags);
        TextRenderer.DrawText(e.Graphics, $"Лимит  {_limit}", note, bounds, Theme.Muted, flags | TextFormatFlags.Right);
        e.Graphics.FillRectangle(brush, 0, Height - 7, Width, 4);
        if (_limit == 0) return;
        brush.Color = _tick * 10 >= _limit * 9 ? Theme.Gold : Theme.Accent;
        e.Graphics.FillRectangle(brush, 0, Height - 7, Math.Max(0, Width * _tick / _limit), 4);
    }
}

internal sealed class BoardLegend : Panel
{
    internal BoardLegend()
    {
        Dock = DockStyle.Bottom;
        Height = 38;
        BackColor = Theme.Surface;
        DoubleBuffered = ResizeRedraw = true;
        AccessibleName = "Еда даёт 10 очков и увеличивает длину, бонус даёт 25 очков.";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var font = Theme.Font(9.5f, FontStyle.Bold);
        BoardPieces.Draw(e.Graphics, false, 9, 10, 18);
        TextRenderer.DrawText(e.Graphics, "Еда  +10", font, new Point(32, 11), Theme.Muted, TextFormatFlags.NoPadding);
        BoardPieces.Draw(e.Graphics, true, 107, 10, 18);
        TextRenderer.DrawText(e.Graphics, "Бонус  +25", font, new Point(130, 11), Theme.Muted, TextFormatFlags.NoPadding);
    }
}
