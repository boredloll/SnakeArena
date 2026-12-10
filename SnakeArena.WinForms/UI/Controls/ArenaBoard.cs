using System.Drawing.Drawing2D;
using SnakeArena.Core.Game;
using SnakeArena.Core.Models;

namespace SnakeArena.WinForms.UI.Controls;

internal sealed class ArenaBoard : Control
{
    private GameSnapshot? _snapshot;

    public ArenaBoard()
    {
        DoubleBuffered = true;
        BackColor = Theme.Surface;
        Dock = DockStyle.Fill;
    }

    public void Show(GameSnapshot snapshot) { _snapshot = snapshot; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_snapshot is null) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Surface);
        int cell = Math.Max(4, Math.Min((Width - 32) / _snapshot.Width, (Height - 32) / _snapshot.Height));
        int boardWidth = cell * _snapshot.Width;
        int boardHeight = cell * _snapshot.Height;
        int left = (Width - boardWidth) / 2;
        int top = (Height - boardHeight) / 2;
        using var field = new SolidBrush(Color.FromArgb(15, 24, 37));
        g.FillRectangle(field, left, top, boardWidth, boardHeight);
        using var gridPen = new Pen(Color.FromArgb(25, 38, 55));
        for (int x = 0; x <= _snapshot.Width; x++) g.DrawLine(gridPen, left + x * cell, top, left + x * cell, top + boardHeight);
        for (int y = 0; y <= _snapshot.Height; y++) g.DrawLine(gridPen, left, top + y * cell, left + boardWidth, top + y * cell);

        void Cell(GridPoint p, Color color, bool round = false)
        {
            var rect = new Rectangle(left + p.X * cell + 2, top + p.Y * cell + 2, cell - 4, cell - 4);
            using var brush = new SolidBrush(color);
            if (round) g.FillEllipse(brush, rect);
            else g.FillRectangle(brush, rect);
        }

        foreach (var p in _snapshot.Obstacles) Cell(p, Theme.Border);
        foreach (var p in _snapshot.Food) Cell(p, Theme.Danger, true);
        foreach (var p in _snapshot.Bonuses) Cell(p, Theme.Gold, true);
        foreach (var snake in _snapshot.Snakes)
        {
            var color = ColorTranslator.FromHtml(snake.ColorHex);
            foreach (var segment in snake.Body.Skip(1)) Cell(segment, Color.FromArgb(snake.IsActive ? 190 : 85, color));
            Cell(snake.Body[0], snake.IsActive ? color : Theme.Muted, true);
        }
    }
}
