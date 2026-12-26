using System.Drawing.Drawing2D;

namespace SnakeArena.WinForms.UI.Controls;

internal static class BoardPieces
{
    // Для еды и бонуса храним по одному спрайту. Поле и легенда используют одинаковые изображения.
    private static readonly Bitmap Apple = Sprite(
        [Color.Transparent, Color.FromArgb(188, 50, 95), Theme.Danger, Color.FromArgb(255, 176, 171),
            Color.White, Theme.Accent, Color.FromArgb(38, 156, 118)],
        [
            "000000055500",
            "000000556000",
            "000000660000",
            "001111011100",
            "013332122210",
            "132442222221",
            "132422222221",
            "122222222221",
            "012222222210",
            "012222222110",
            "001221122100",
            "000110011000"
        ]);

    private static readonly Bitmap Gem = Sprite(
        [Color.Transparent, Color.FromArgb(222, 130, 45), Theme.Gold, Color.FromArgb(255, 231, 141), Color.White],
        [
            "000001100000",
            "000013310000",
            "000134431000",
            "001343332100",
            "013433222210",
            "133332222221",
            "132222222211",
            "012222222110",
            "001222221100",
            "000122211000",
            "000012110000",
            "000001100000"
        ]);

    private static Bitmap Sprite(Color[] palette, string[] rows)
    {
        var bitmap = new Bitmap(rows[0].Length, rows.Length);
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
                bitmap.SetPixel(x, y, palette[rows[y][x] - '0']);
        return bitmap;
    }

    public static void Draw(Graphics g, bool bonus, int x, int y, int cell)
    {
        int pad = cell / 10;
        int size = cell - pad * 2;
        if (size < 10)
        {
            using var brush = new SolidBrush(bonus ? Theme.Gold : Theme.Danger);
            if (bonus) g.FillRectangle(brush, x + pad, y + pad, size, size);
            else g.FillEllipse(brush, x + pad, y + pad, size, size);
            return;
        }
        var original = g.Save();
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(bonus ? Gem : Apple, new Rectangle(x + pad, y + pad, size, size));
        g.Restore(original);
    }
}
