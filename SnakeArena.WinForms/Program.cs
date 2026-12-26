using SnakeArena.WinForms.UI;

namespace SnakeArena.WinForms;

internal static class Program
{
    [STAThread]
    // Вход в приложение Windows Forms и выбор начального экрана по аргументам запуска.
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        using var form = new MainForm();
        if (args is ["--online", "1" or "2"])
        {
            int player = int.Parse(args[1]);
            form.OpenOnline(player);
            var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(screen.Left + Math.Max(0, screen.Width - form.Width) * player / 3,
                screen.Top + Math.Max(0, screen.Height - form.Height) * player / 3);
        }
        Application.Run(form);
    }
}
