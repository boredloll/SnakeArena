using System.Drawing.Drawing2D;

namespace SnakeArena.WinForms.UI.Controls;

internal sealed class Arcade : Panel
{
    private static readonly Lazy<Bitmap> Artwork = new(() =>
    {
        using var stream = typeof(Arcade).Assembly.GetManifestResourceStream("Dusk.png")
            ?? throw new InvalidOperationException("Не найдена иллюстрация арены.");
        using var source = Image.FromStream(stream);
        return new Bitmap(source);
    });
    public Arcade()
    {
        DoubleBuffered = ResizeRedraw = true;
        BackColor = Color.FromArgb(21, 22, 53);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 100 || Height < 80) return;
        var g = e.Graphics;
        var original = g.Save();
        g.Clear(Theme.Background);
        using var outline = new GraphicsPath();
        outline.AddRoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), new Size(12, 12));
        g.SetClip(outline, CombineMode.Intersect);
        using var fill = new SolidBrush(BackColor);
        g.FillRectangle(fill, ClientRectangle);
        var art = Artwork.Value;
        // Яблоко находится на отметке 40% по ширине изображения. В узком окне оставляем место для заголовка.
        int maxArtWidth = Math.Max(1, Math.Min(Width - 80, (Width - 436) * 5 / 3));
        int w = Math.Min(maxArtWidth, Math.Max(Height * 2, (int)(Width * .72)));
        int h = w * art.Height / art.Width;
        int x = Width - w;
        if (h < Height)
        {
            // В высоких окнах обрезаем изображение по бокам, сохраняя центр.
            int fullWidth = Height * art.Width / art.Height;
            x -= (fullWidth - w) / 2;
            w = fullWidth;
            h = Height;
        }
        g.InterpolationMode = InterpolationMode.Bilinear;
        g.DrawImage(art, new Rectangle(x, (Height - h) / 3, w, h));
        int fadeWidth = Math.Max(1, Math.Max(w * 36 / 100, 418 - x));
        using var fade = new LinearGradientBrush(new Rectangle(x - 1, 0, fadeWidth, Height),
            BackColor, Color.FromArgb(0, BackColor), 0f);
        fade.Blend = new Blend { Factors = [0, .08f, .52f, 1], Positions = [0, .3f, .72f, 1] };
        g.FillRectangle(fade, x, 0, fadeWidth - 1, Height);
        g.Restore(original);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var edge = new Pen(Color.FromArgb(78, 132, 124, 219));
        g.DrawPath(edge, outline);
    }
}
