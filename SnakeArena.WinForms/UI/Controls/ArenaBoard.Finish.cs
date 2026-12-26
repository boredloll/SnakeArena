using System.Drawing.Drawing2D;
using SnakeArena.Core.Statistics;

namespace SnakeArena.WinForms.UI.Controls;

internal sealed partial class ArenaBoard
{
    private readonly List<StyledButton> _actions = [];
    private readonly StyledButton _reveal = new("Итог матча") { Visible = false, Size = new Size(138, 38) };
    private MatchResult? _result;
    private bool _collapsed;

    // Рисует итог матча поверх поля и предоставляет переход к подробным результатам.
    public void Finish(MatchResult result, Action details)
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
        AddAction("Результаты", details, true);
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
        _result = null;
        _collapsed = false;
        _reveal.Visible = false;
        foreach (var button in _actions) button.Dispose();
        _actions.Clear();
    }

    private Rectangle FinishBounds()
    {
        int w = Math.Clamp(Width - 24, 1, 430);
        int h = Math.Clamp(Height - 20, 1, 182);
        return new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);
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
            _actions[i].Visible = !_collapsed;
        }
    }

    private void PaintFinish(Graphics g)
    {
        if (_result == null || _collapsed) return;
        var box = FinishBounds();
        if (box.Width < 80 || box.Height < 100) return;
        var players = _result.Players;
        var leader = players.FirstOrDefault();
        bool solo = players.Count == 1;
        bool tie = players.Count > 1 && players[1].Place == 1;
        var accent = solo ? Theme.Accent : tie ? Theme.Violet : Theme.Gold;
        using var paint = new SolidBrush(Color.FromArgb(135, Theme.Background));
        g.FillRectangle(paint, ClientRectangle);
        using var path = new GraphicsPath();
        path.AddRoundedRectangle(box, new Size(12, 12));
        paint.Color = Theme.Surface;
        g.FillPath(paint, path);
        using var outline = new Pen(Theme.Border);
        g.DrawPath(outline, path);

        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        void Line(string text, int offset, int height, float size, Color color, FontStyle style)
        {
            using var font = Theme.Font(size, style);
            paint.Color = color;
            g.DrawString(text, font, paint, new RectangleF(box.Left + 12, box.Top + offset, box.Width - 24, height), center);
        }
        string title = solo ? leader!.EliminationReason : tie ? "Ничья" : $"Победитель — {_result.Winner}";
        Line(title, 14, 38, 15, accent, FontStyle.Bold);
        string info = $"Очки  {leader?.Score}     •     Длина  {leader?.Length}";
        if (tie)
            info = leader!.EliminationReason.Contains("Лобовое")
                ? "Лобовое столкновение равных по длине" : "У лидеров одинаковый результат";
        Line(info, 54, 24, 10, Theme.Text, FontStyle.Regular);
        Line($"Ходов  {_result.Ticks}", 82, 23, 10, Theme.Muted, FontStyle.Regular);
    }
}
