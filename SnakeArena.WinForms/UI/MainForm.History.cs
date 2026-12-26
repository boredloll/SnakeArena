using SnakeArena.Core.Statistics;
using SnakeArena.Network.Client;
using SnakeArena.WinForms.UI.Controls;

namespace SnakeArena.WinForms.UI;

public sealed partial class MainForm
{
    private string _historyFilter = "Все";
    private int _historyPage;

    // Загружает результаты, применяет фильтр по режиму и разбивает список на страницы.
    private Control BuildHistory()
    {
        const int pageSize = 10;
        var page = Page("История матчей");
        var body = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        ((TableLayoutPanel)page.Tag!).Controls.Add(body, 0, 1);
        var toolbar = new Panel { Dock = DockStyle.Top, Height = 52, Padding = new Padding(28, 0, 28, 12) };
        var sync = new StyledButton("Загрузить с сервера") { Width = 196, Dock = DockStyle.Right };
        var filters = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        toolbar.Controls.AddRange([filters, sync]);
        var notice = Label("", 10, FontStyle.Regular, Theme.Gold, 0, 0, 700);
        notice.Padding = new Padding(28, 0, 28, 6);
        notice.Height = 36;
        notice.Dock = DockStyle.Top;
        notice.Visible = false;
        var column = new VerticalStackPanel();
        var pages = new Panel { Dock = DockStyle.Bottom, Height = 66 };
        var previous = new StyledButton("Назад") { Bounds = new Rectangle(28, 8, 118, 40) };
        var number = Label("", 10, FontStyle.Bold, Theme.Muted, 16, 158, 120);
        number.TextAlign = ContentAlignment.MiddleCenter;
        var next = new StyledButton("Дальше") { Bounds = new Rectangle(290, 8, 118, 40) };
        pages.Controls.AddRange([previous, number, next]);
        body.Controls.AddRange([column, pages, notice, toolbar]);

        static string Mode(MatchResult result) =>
            result.RoomCode != null ? "По сети" : result.Players.Count == 1 ? "Тренировка" : "Турнир";

        IReadOnlyList<MatchResult> matches = [];
        void ShowPage()
        {
            var list = matches.Where(m => _historyFilter == "Все" || Mode(m) == _historyFilter).ToArray();
            int total = Math.Max(1, (list.Length + pageSize - 1) / pageSize);
            _historyPage = Math.Clamp(_historyPage, 0, total - 1);
            pages.Visible = total > 1;
            previous.Enabled = _historyPage > 0;
            next.Enabled = _historyPage < total - 1;
            number.Text = $"{_historyPage + 1} из {total}";
            foreach (StyledButton button in filters.Controls) button.Selected = button.Name == _historyFilter;
            column.SuspendLayout();
            column.AutoScrollPosition = Point.Empty;
            while (column.Controls.Count > 0) column.Controls[0].Dispose();
            if (list.Length == 0)
            {
                var empty = new CardPanel { Height = 94 };
                empty.Controls.Add(Label("Пока нет завершённых матчей.", 14, FontStyle.Bold, Theme.Muted, 30, 22, 700));
                column.Controls.Add(empty);
            }
            foreach (var match in list.Skip(_historyPage * pageSize).Take(pageSize))
                column.Controls.Add(HistoryRow(match));
            column.ResumeLayout(true);
        }

        void Reload()
        {
            _skippedResults = 0;
            matches = _results.List();
            if (matches.FirstOrDefault() is { } recent &&
                (_currentResult == null || _currentResult.FinishedAt < recent.FinishedAt)) _currentResult = recent;
            if (!matches.Any(m => Mode(m) == _historyFilter)) _historyFilter = "Все";
            notice.Visible = _skippedResults > 0;
            notice.Text = $"Пропущено файлов с ошибками чтения — {_skippedResults}. Они оставлены на диске.";
            while (filters.Controls.Count > 0) filters.Controls[0].Dispose();
            foreach (var mode in new[] { "Все", "Турнир", "Тренировка", "По сети" })
            {
                int count = matches.Count(r => mode == "Все" || Mode(r) == mode);
                var filter = new StyledButton($"{mode}  {count}") { Name = mode, Height = 40,
                    Width = mode == "Тренировка" ? 156 : 122, Margin = new Padding(0, 0, 8, 0), Enabled = count > 0 };
                filter.Click += (_, _) => { _historyFilter = mode; _historyPage = 0; ShowPage(); };
                filters.Controls.Add(filter);
            }
            ShowPage();
        }

        previous.Click += (_, _) => { _historyPage--; ShowPage(); };
        next.Click += (_, _) => { _historyPage++; ShowPage(); };
        sync.Click += async (_, _) =>
        {
            sync.Enabled = false;
            sync.Text = "Загрузка…";
            try
            {
                using var client = new ArenaClient(OnlineAddress);
                var results = await client.ListResultsAsync();
                await Task.Run(() => { foreach (var match in results) _results.Save(match); });
                if (body.IsDisposed) return;
                _historyFilter = "Все";
                _historyPage = 0;
                Reload();
                sync.Text = $"На сервере  {results.Count}";
            }
            catch (Exception ex)
            {
                if (body.IsDisposed) return;
                notice.Text = ConnectionError(ex);
                notice.Visible = true;
                sync.Text = "Повторить загрузку";
            }
            finally { if (!sync.IsDisposed) sync.Enabled = true; }
        };
        try { Reload(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            pages.Visible = false;
            notice.Text = "Не удалось прочитать историю. Проверьте доступ к папке результатов.";
            notice.Visible = true;
        }
        return page;
    }

    private CardPanel HistoryRow(MatchResult match)
    {
        var row = new CardPanel { Height = 96 };
        var color = match.RoomCode != null ? Theme.Sky : match.Players.Count == 1 ? Theme.Accent : Theme.Gold;
        row.Controls.Add(Label($"{match.Mode}    ·    {match.FinishedAt.ToLocalTime():dd.MM.yyyy HH:mm}",
            11, FontStyle.Bold, color, 16, 22, 650));
        string summary = match.Players.Count == 1 ? $"{match.Players[0].Name}   ·   {match.Players[0].EliminationReason}" :
            $"{match.Winner}   ·   Участников {match.Players.Count}";
        row.Controls.Add(Label($"{summary}   ·   Ходов {match.Ticks}", 10, FontStyle.Regular, Theme.Muted, 50, 22, 700));
        var open = new StyledButton("Открыть") { Size = new Size(130, 42) };
        row.Resize += (_, _) =>
        {
            open.Location = new Point(row.ClientSize.Width - 150, 27);
            foreach (var label in row.Controls.OfType<Label>()) label.Width = Math.Max(1, open.Left - label.Left - 12);
        };
        open.Click += (_, _) => Navigate("Результаты", match);
        row.Controls.Add(open);
        return row;
    }
}
