using System.Drawing.Drawing2D;
using SnakeArena.Core.Game;
using SnakeArena.Core.Models;

namespace SnakeArena.WinForms.UI.Controls;

internal sealed partial class ArenaBoard : Control
{
    private GameSnapshot? _snapshot;
    private int _columns = 30, _rows = 22;

    public void ResetPreview()
    {
        if (_snapshot == null && _result == null) return;
        ClearFinish();
        _snapshot = null;
        Invalidate();
    }

    public ArenaBoard()
    {
        DoubleBuffered = ResizeRedraw = true;
        SetStyle(ControlStyles.Opaque, true);
        BackColor = Theme.Surface;
        Dock = DockStyle.Fill;
        Controls.Add(_reveal);
        _reveal.Click += (_, _) =>
        {
            _collapsed = false;
            LayoutFinish();
            Invalidate();
        };
        Resize += (_, _) => LayoutFinish();
    }

    // Принимает готовый снимок движка и запрашивает перерисовку поля.
    public void Show(GameSnapshot snapshot)
    {
        if (_result != null && !snapshot.IsFinished) ClearFinish();
        _columns = snapshot.Width;
        _rows = snapshot.Height;
        _snapshot = snapshot;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int columns = _columns, rows = _rows;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.None;
        g.Clear(Theme.Surface);
        int cell = Math.Max(1, Math.Min((Width - 32) / columns, (Height - 32) / rows));
        int boardWidth = cell * columns;
        int boardHeight = cell * rows;
        int left = (Width - boardWidth) / 2;
        int top = (Height - boardHeight) / 2;
        using var field = new SolidBrush(Theme.Ink);
        g.FillRectangle(field, left, top, boardWidth, boardHeight);
        using var gridPen = new Pen(Color.FromArgb(30, 37, 64));
        for (int x = 0; x <= columns; x++) g.DrawLine(gridPen, left + x * cell, top, left + x * cell, top + boardHeight);
        for (int y = 0; y <= rows; y++) g.DrawLine(gridPen, left, top + y * cell, left + boardWidth, top + y * cell);

        using var edge = new Pen(Theme.Border);
        g.DrawRectangle(edge, left, top, boardWidth, boardHeight);
        if (_snapshot == null) return;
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
        foreach (var p in _snapshot.Food) BoardPieces.Draw(g, false, left + p.X * cell, top + p.Y * cell, cell);
        foreach (var p in _snapshot.Bonuses) BoardPieces.Draw(g, true, left + p.X * cell, top + p.Y * cell, cell);
        foreach (var snake in _snapshot.Snakes.Where(s => s.IsActive))
        {
            var color = ColorTranslator.FromHtml(snake.ColorHex);
            for (int i = snake.Length - 1; i > 0; i--)
            {
                var p = snake.Body[i];
                var prev = snake.Body[i - 1];
                var body = Theme.Mix(color, Theme.Ink, .12f + .38f * i / snake.Length);
                Tile(p, body, .6f, (prev.X - p.X) / 2f, (prev.Y - p.Y) / 2f);
                Tile(p, body, .86f);
                if (snake.Look?.Pattern == 1 && i % 2 == 1)
                    Tile(p, Theme.Mix(color, Color.White, .5f), .66f);
                else if (snake.Look?.Pattern == 2)
                    Tile(p, Theme.Ink, .41f);
                else Tile(p, Color.FromArgb(72, Color.White), .25f, -.17f, -.17f);
            }
            var head = snake.Body[0];
            int x = left + head.X * cell, y = top + head.Y * cell;
            int corner = Math.Max(1, cell / 6);
            brush.Color = color;
            g.FillRectangle(brush, x + corner, y, cell - 2 * corner, cell);
            g.FillRectangle(brush, x, y + corner, cell, cell - 2 * corner);
            brush.Color = Theme.Mix(color, Theme.Ink, .28f);
            g.FillRectangle(brush, x + corner, y + cell - Math.Max(1, cell / 10), cell - 2 * corner, Math.Max(1, cell / 10));
            if (snake.Look?.Pattern == 1) Tile(head, Color.White, .24f);
            if (snake.Look?.Pattern == 2) Tile(head, Theme.Ink, .28f);
            var (dx, dy) = snake.Direction switch
            {
                Direction.Left => (-1, 0), Direction.Right => (1, 0),
                Direction.Up => (0, -1), _ => (0, 1)
            };
            for (float side = -.22f; side <= .22f; side += .44f)
            {
                float ex = dx * .14f + dy * side, ey = dy * .14f - dx * side;
                if (cell >= 12) Tile(head, Color.White, .32f, ex, ey);
                Tile(head, Theme.Ink, .2f, ex + dx * .06f, ey + dy * .06f);
            }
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
