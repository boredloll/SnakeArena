using SnakeArena.Core.Game;
using SnakeArena.Core.Statistics;
using SnakeArena.WinForms.UI.Controls;

namespace SnakeArena.WinForms.UI;

public sealed partial class MainForm
{
    // В кадре тренировки сохраняется строка команды, которую можно подсветить при просмотре.
    private sealed record RecordedFrame(GameSnapshot State, int Line);
    private sealed class Recording
    {
        private const int Capacity = 601; // начальное положение и до 600 ходов
        private readonly Queue<RecordedFrame> _frames = new(Capacity);

        public void Start(GameEngine game)
        {
            _frames.Clear();
            Append(game.Snapshot());
        }

        public void Append(GameSnapshot state, int line = 0)
        {
            // При заполнении буфера удаляем самый старый кадр, чтобы объём записи оставался ограниченным.
            if (_frames.Count == Capacity) _frames.Dequeue();
            _frames.Enqueue(new RecordedFrame(state, line));
        }

        public RecordedFrame[] Finish()
        {
            var frames = _frames.ToArray();
            _frames.Clear();
            return frames;
        }
    }

    private readonly Recording _practiceFrames = new();
    private readonly Recording _matchFrames = new();
    // Для просмотра тренировки сохраняем текст скрипта, с которым она была запущена.
    private sealed record Replay(MatchResult Result, RecordedFrame[] Frames, string? Source);
    private Replay? _lastReplay;
    private ReplaySlider? _timeline;

    private Control BuildReplay(Replay replay)
    {
        var frames = replay.Frames;
        var result = replay.Result;
        var page = Page($"Повтор   ·   Ходы {frames[0].State.Tick}–{frames[^1].State.Tick}");
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = Padding.Empty,
            Padding = new Padding(28, 0, 28, 24)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 290));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        ((TableLayoutPanel)page.Tag!).Controls.Add(root, 0, 1);
        var board = new ArenaBoard();
        var card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 0), Padding = new Padding(8) };
        var timeline = new ReplaySlider(frames.Length - 1);
        _timeline = timeline;
        var strip = new Panel { Dock = DockStyle.Bottom, Height = 38 };
        var tick = Label("", 10, FontStyle.Bold, Theme.Accent, 0, 0, 100);
        tick.Dock = DockStyle.Left;
        tick.TextAlign = ContentAlignment.MiddleCenter;
        tick.Padding = new Padding(10, 0, 0, 0);
        strip.Controls.AddRange([timeline, tick]);
        card.Controls.AddRange([board, strip]);
        root.Controls.Add(card, 0, 0);
        var roster = CreateRoster();
        root.Controls.Add(roster, 1, 0);
        ScriptEditor? code = null;
        Label? caption = null;
        if (replay.Source is { } source)
        {
            _playersPanel!.Dock = DockStyle.Top;
            _playersPanel.Height = 118;
            code = new ScriptEditor
            {
                Text = source, ReadOnly = true, Font = Theme.Code(10),
                BackColor = Theme.Ink, ForeColor = Theme.Text
            };
            caption = Label("", 10, FontStyle.Bold, Theme.Accent, 0, 0, 220);
            caption.Dock = DockStyle.Top;
            caption.Height = 42;
            caption.TextAlign = ContentAlignment.MiddleLeft;
            var editor = InputFrame(code, 10);
            editor.Dock = DockStyle.Fill;
            roster.Controls.Add(caption);
            caption.BringToFront();
            roster.Controls.Add(editor);
            editor.BringToFront();
        }

        var timer = new System.Windows.Forms.Timer { Interval = 200 };
        page.Disposed += (_, _) => timer.Dispose();
        int position = 0;
        var previous = new StyledButton("Назад");
        var play = new StyledButton("Смотреть", true);
        var next = new StyledButton("Вперёд");
        var back = new StyledButton("К результатам");
        void ShowFrame(int index)
        {
            position = Math.Clamp(index, 0, frames.Length - 1);
            var (frame, line) = frames[position];
            if (code != null && caption != null)
            {
                caption.Text = line > 0 ? $"  Строка {line}" : "  Код";
                code.MarkLine(line);
                code.Select(line > 0 ? Math.Max(0, code.GetFirstCharIndexFromLine(line - 1)) : 0, 0);
                code.ScrollToCaret();
            }
            board.Show(frame);
            RenderPlayers(frame);
            tick.Text = $"ТИК {frame.Tick:0000}";
            timeline.UpdatePosition(position);
            previous.Enabled = position > 0;
            next.Enabled = position < frames.Length - 1;
            if (!next.Enabled) timer.Stop();
            play.Text = timer.Enabled ? "Пауза" : next.Enabled ? "Смотреть" : "Сначала";
        }
        void Seek(int index)
        {
            timer.Stop();
            ShowFrame(index);
        }
        timeline.Seek += Seek;
        previous.Click += (_, _) => Seek(position - 1);
        next.Click += (_, _) => Seek(position + 1);
        timer.Tick += (_, _) => ShowFrame(position + 1);
        play.Click += (_, _) =>
        {
            if (timer.Enabled) Seek(position);
            else
            {
                timer.Start();
                ShowFrame(next.Enabled ? position : 0);
            }
        };
        back.Click += (_, _) => Navigate("Результаты", result);
        var actions = ButtonRow(previous, play, next);
        actions.Margin = new Padding(0, 0, 12, 0);
        root.Controls.Add(actions, 0, 1);
        root.Controls.Add(ButtonRow(back), 1, 1);
        ShowFrame(0);
        return page;
    }
}
