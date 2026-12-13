using System.Drawing.Drawing2D;
using SnakeArena.Core.Game;
using SnakeArena.Core.Models;

namespace SnakeArena.WinForms.UI.Controls;

internal sealed partial class ArenaBoard : Control
{
    private GameSnapshot? _snapshot;

    public ArenaBoard()
    {
        DoubleBuffered = ResizeRedraw = true;
        BackColor = Theme.Surface;
        Dock = DockStyle.Fill;
        Controls.Add(_reveal);
        _reveal.Click += (_, _) =>
        {
            _collapsed = false;
            LayoutFinish();
            Invalidate();
        };
        _animation.Tick += (_, _) => AdvanceFinish();
        Resize += (_, _) => LayoutFinish();
    }

    public void Show(GameSnapshot snapshot)
    {
        if (_result != null && !snapshot.IsFinished) ClearFinish();
        _snapshot = snapshot;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_snapshot is null)
        {
            using var font = Theme.Font(13, FontStyle.Bold);
            TextRenderer.DrawText(e.Graphics, "Ожидание начала матча", font, ClientRectangle,
                Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            PaintFinish(e.Graphics);
            return;
        }
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Surface);
        int cell = Math.Max(1, Math.Min((Width - 32) / _snapshot.Width, (Height - 32) / _snapshot.Height));
        int boardWidth = cell * _snapshot.Width;
        int boardHeight = cell * _snapshot.Height;
        int left = (Width - boardWidth) / 2;
        int top = (Height - boardHeight) / 2;
        using var field = new SolidBrush(Color.FromArgb(13, 13, 29));
        g.FillRectangle(field, left, top, boardWidth, boardHeight);
        using var gridPen = new Pen(Color.FromArgb(33, 33, 58));
        for (int x = 0; x <= _snapshot.Width; x++) g.DrawLine(gridPen, left + x * cell, top, left + x * cell, top + boardHeight);
        for (int y = 0; y <= _snapshot.Height; y++) g.DrawLine(gridPen, left, top + y * cell, left + boardWidth, top + y * cell);

        using var edge = new Pen(Theme.Violet, 2);
        g.DrawRectangle(edge, left, top, boardWidth, boardHeight);
        using var brush = new SolidBrush(Theme.Text);
        void Tile(GridPoint p, Color color, float size, float dx = 0, float dy = 0, bool circle = false)
        {
            float x = left + (p.X + .5f + dx - size/2) * cell;
            float y = top + (p.Y + .5f + dy - size/2) * cell;
            brush.Color = color;
            if (circle) g.FillEllipse(brush, x, y, cell*size, cell*size);
            else g.FillRectangle(brush, x, y, cell*size, cell*size);
        }
        foreach (var p in _snapshot.Obstacles)
        {
            Tile(p, Theme.Border, .92f);
            Tile(p, Theme.SurfaceAlt, .77f, 0, .06f);
        }
        foreach (var p in _snapshot.Food.Concat(_snapshot.Bonuses))
        {
            bool bonus = _snapshot.Bonuses.Contains(p);
            var color = bonus ? Theme.Gold : Theme.Danger;
            Tile(p, Color.FromArgb(36,color), 1.35f, circle:true);
            Tile(p, color, .68f, circle:!bonus);
            Tile(p, Color.White, .15f, -.1f, -.1f);
            if (!bonus) Tile(p,Theme.Accent,.19f,.1f,-.35f);
        }
        foreach (var snake in _snapshot.Snakes.Where(s => s.IsActive))
        {
            var color = ColorTranslator.FromHtml(snake.ColorHex);
            var body = Color.FromArgb(211, color);
            foreach (var p in snake.Body.Skip(1))
            {
                Tile(p,body,.86f);
                Tile(p,Color.FromArgb(60,Color.White),.25f,-.17f,-.17f);
            }
            var head = snake.Body[0];
            Tile(head, Color.FromArgb(38,color), 1.5f, circle:true);
            Tile(head, color, .98f);
            var (dx, dy) = snake.Direction switch
            {
                Direction.Left => (-1, 0), Direction.Right => (1, 0),
                Direction.Up => (0, -1), _ => (0, 1)
            };
            foreach (float side in new[]{-.23f,.23f})
                Tile(head,Theme.Background,.2f,dx*.18f+dy*side,dy*.18f-dx*side);
        }
        if (_snapshot.IsFinished)
        {
            foreach (var snake in _snapshot.Snakes.Where(s => !s.IsActive && s.TicksSurvived == _snapshot.Tick - 1))
            {
                var point = snake.Body[0];
                if (_snapshot.Snakes.Any(s => s.IsActive && s.Body.Contains(point))) continue;
                var color = ColorTranslator.FromHtml(snake.ColorHex);
                Tile(point, Color.FromArgb(65, color), 1.65f, circle: true);
                using var cross = new Pen(color, Math.Max(2, cell * .16f));
                float x = left + (point.X + .5f) * cell, y = top + (point.Y + .5f) * cell;
                float r = cell * .36f;
                g.DrawLine(cross, x-r, y-r, x+r, y+r);
                g.DrawLine(cross, x+r, y-r, x-r, y+r);
            }
        }
        PaintFinish(g);
    }
}
