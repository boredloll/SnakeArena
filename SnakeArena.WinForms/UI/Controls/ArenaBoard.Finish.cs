using System.Diagnostics;
using System.Drawing.Drawing2D;
using SnakeArena.Core.Statistics;

namespace SnakeArena.WinForms.UI.Controls;

internal sealed partial class ArenaBoard
{
    private readonly System.Windows.Forms.Timer _animation = new() { Interval = 16 };
    private readonly Stopwatch _elapsed = new();
    private readonly List<StyledButton> _actions = [];
    private readonly StyledButton _reveal = new("Итог матча") { Visible = false, Size = new Size(138, 38) };
    private MatchResult? _result;
    private float _progress;
    private bool _collapsed;

    public void Finish(MatchResult result, Action details, Action? replay, bool animate = true)
    {
        if (_result?.Id == result.Id) return;
        ClearFinish();
        _result = result;
        AddAction("К полю", () =>
        {
            _collapsed = true;
            LayoutFinish();
            Invalidate();
        });
        if (replay != null) AddAction("Ещё раз", replay);
        AddAction("Результаты", details, true);
        _progress = animate ? 0 : 1;
        if (animate)
        {
            _elapsed.Restart();
            _animation.Start();
        }
        LayoutFinish();
        Invalidate();
    }

    private void AddAction(string text, Action action, bool primary = false)
    {
        var button = new StyledButton(text, primary) { Visible = false };
        button.Click += (_, _) => action();
        _actions.Add(button);
        Controls.Add(button);
    }

    private void ClearFinish()
    {
        _animation.Stop();
        _elapsed.Reset();
        _result = null;
        _collapsed = false;
        _progress = 0;
        _reveal.Visible = false;
        foreach (var button in _actions) button.Dispose();
        _actions.Clear();
    }

    private void AdvanceFinish()
    {
        // Hold the final positions before fading in the score and controls.
        double t = Math.Clamp((_elapsed.Elapsed.TotalMilliseconds - 850) / 550, 0, 1);
        _progress = (float)(t * t * (3 - 2 * t));
        if (t >= 1)
        {
            _animation.Stop();
            _elapsed.Stop();
            LayoutFinish();
        }
        if (t > 0) Invalidate();
    }

    private Rectangle FinishBounds()
    {
        int w = Math.Clamp(Width - 24, 1, 430);
        int h = Math.Clamp(Height - 20, 1, 236);
        return new Rectangle((Width - w) / 2, (Height - h) / 2 + (int)(18 * (1 - _progress)), w, h);
    }

    private void LayoutFinish()
    {
        if (_result == null) return;
        var card = FinishBounds();
        _reveal.Location = new Point(Width - _reveal.Width - 12, Height - _reveal.Height - 12);
        _reveal.Visible = _collapsed;
        int available = card.Width - 32 + 8;
        for (int i = 0; i < _actions.Count; i++)
        {
            int x = i * available / _actions.Count;
            int right = (i + 1) * available / _actions.Count;
            _actions[i].Bounds = new Rectangle(card.Left + 16 + x, card.Bottom - 56, Math.Max(1, right - x - 8), 40);
            _actions[i].Visible = !_collapsed && _progress >= 1;
        }
    }

    private void PaintFinish(Graphics g)
    {
        if (_result == null || _collapsed || _progress == 0) return;
        var box = FinishBounds();
        if (box.Width < 80 || box.Height < 100) return;
        var players = _result.Players;
        var leader = players.FirstOrDefault();
        bool solo = players.Count == 1;
        bool tie = players.Count > 1 && players[1].Place == 1;
        var accent = solo ? Theme.Accent : tie ? Theme.Violet : Theme.Gold;
        int alpha = (int)(255 * _progress);
        using var paint = new SolidBrush(Color.FromArgb((int)(135 * _progress), Theme.Background));
        g.FillRectangle(paint, ClientRectangle);
        using var path = new GraphicsPath();
        path.AddRoundedRectangle(box, new Size(16, 16));
        paint.Color = Color.FromArgb(alpha, Theme.Surface);
        g.FillPath(paint, path);
        using var outline = new Pen(Color.FromArgb((int)(alpha * .65f), accent), 1.5f);
        g.DrawPath(outline, path);

        string[] symbol = solo ? ["11111","10001","10101","10001","11111"] :
            tie ? ["0000000","1111111","0000000","1111111","0000000"] :
            ["111111111","101111101","011111110","000111000","000010000","001111100"];
        paint.Color = Color.FromArgb(alpha, accent);
        g.SmoothingMode = SmoothingMode.None;
        for (int y = 0; y < symbol.Length; y++)
        for (int x = 0; x < symbol[y].Length; x++)
            if (symbol[y][x] == '1')
                g.FillRectangle(paint, Width / 2 - symbol[y].Length * 2 + x * 4, box.Top + 18 + y * 4, 4, 4);

        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        void Line(string text, int offset, int height, float size, Color color, FontStyle style)
        {
            using var font = Theme.Font(size, style);
            paint.Color = Color.FromArgb(alpha, color);
            g.DrawString(text, font, paint, new RectangleF(box.Left + 12, box.Top + offset, box.Width - 24, height), center);
        }
        Line(solo ? "ТРЕНИРОВКА ЗАВЕРШЕНА" : tie ? "МАТЧ ЗАВЕРШЁН" : "ПОБЕДИТЕЛЬ",
            48, 23, 10, accent, FontStyle.Bold);
        Line(solo ? leader!.EliminationReason : _result.Winner, 72, 46, solo ? 15 : 21, Theme.Text, FontStyle.Bold);
        string info = $"Очки  {leader?.Score}     •     Длина  {leader?.Length}";
        if (tie)
            info = leader!.EliminationReason.Contains("Лобовое")
                ? "Лобовое столкновение равных по длине" : "У лидеров одинаковый результат";
        Line(info, 117, 24, 10, Theme.Text, FontStyle.Regular);
        Line($"Тиков  {_result.Ticks}     •     Поле  {_result.Width} × {_result.Height}", 141, 23, 9, Theme.Muted, FontStyle.Regular);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _animation.Dispose();
        base.Dispose(disposing);
    }
}
