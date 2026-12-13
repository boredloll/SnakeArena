using System.Drawing.Drawing2D;

namespace SnakeArena.WinForms.UI.Controls;

internal sealed class Arcade : Panel
{
    public Arcade()
    {
        DoubleBuffered = ResizeRedraw = true;
        BackColor = Theme.Surface;
        Height = 300;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (Width < 100) return;
        using var brush = new SolidBrush(Color.White);
        void Pixel(int x, int y, int w, int h, int rgb)
        {
            brush.Color = Color.FromArgb(255, Color.FromArgb(rgb));
            g.FillRectangle(brush, x, y, w, h);
        }

        // Draw in a fixed pixel grid anchored to the right of the banner.
        var state = g.Save();
        int scale = Math.Clamp((Width - 385) / 100, 3, 5);
        g.TranslateTransform(Width - 105 * scale, (Height - 60 * scale) / 2);
        g.ScaleTransform(scale, scale);
        using var sky = new LinearGradientBrush(new Point(0,-24), new Point(0,84),
            Color.FromArgb(25,21,64), Color.FromArgb(151,75,243));
        g.FillRectangle(sky,-60,-24,165,108);
        var random = new Random(87);
        for (int i = 0; i < 85; i++)
            Pixel(random.Next(-42,105),random.Next(-22,40),1,1,0x9588e5);
        for (int y = -21; y <= 21; y++)
        {
            int half = (int)Math.Sqrt(455 - y*y);
            if (y < 6 || y%3 != 0) Pixel(71-half,26+y,half*2,1,0xffd181-y*0x0102);
        }
        for (int layer = 0; layer < 3; layer++)
        for (int x = -50; x < 105; x+=2)
        {
            int y = 39 + layer*9 + (int)(6*Math.Sin(x*.14+layer*2)+3*Math.Sin(x*.31));
            Pixel(x,y,2,85-y,layer switch { 0=>0x653cb2, 1=>0x392774, _=>0x211c4f });
        }
        // Layered outlines, shadow, scales and highlights.
        Point[] spine = [new(102,51),new(85,51),new(85,39),new(65,39),new(65,50),new(40,50),new(40,35),new(54,35),new(54,20),new(43,20)];
        foreach (var (r,dy,c) in new[]{(7,1,0x120f32),(5,1,0x118978),(5,-1,0x35efad),(4,-2,0xa6ffcf),(4,0,0x35efad)})
        foreach (var (a,b) in spine.Zip(spine.Skip(1)))
            Pixel(Math.Min(a.X,b.X)-r,Math.Min(a.Y,b.Y)-r+dy,
                Math.Abs(a.X-b.X)+2*r,Math.Abs(a.Y-b.Y)+2*r,c);
        foreach (var p in spine.Skip(1).Take(8)) Pixel(p.X-2,p.Y,3,2,0x1ac18b);
        Pixel(29,10,24,20,0x120f32);
        Pixel(26,13,28,14,0x120f32);
        Pixel(30,12,21,16,0x118978);
        Pixel(28,14,24,11,0x35efad);
        Pixel(31,12,20,12,0x35efad);
        Pixel(32,12,17,2,0xa6ffcf);
        Pixel(37,15,7,8,0x120f32);
        Pixel(38,16,3,3,0xffffff);
        Pixel(30,19,2,2,0x120f32);
        Pixel(44,23,4,2,0xff83a0);
        Pixel(26,24,10,2,0x120f32);
        Pixel(20,25,8,2,0xff4c80);
        Pixel(18,24,3,1,0xff4c80);
        Pixel(18,27,3,1,0xff4c80);
        Pixel(10,26,2,5,0x231743);
        Pixel(12,25,4,3,0x88ff93);
        Pixel(6,30,10,10,0xa92560);
        Pixel(4,31,14,7,0xff4774);
        Pixel(6,29,10,8,0xff4774);
        Pixel(7,31,3,2,0xffdec9);
        g.Restore(state);

        int edge = Width - 105 * scale;
        using var fade = new LinearGradientBrush(new Rectangle(edge-34*scale,0,40*scale,Height),
            Theme.Surface, Color.Transparent, 0f);
        brush.Color = Theme.Surface;
        g.FillRectangle(brush,0,0,edge-33*scale,Height);
        g.FillRectangle(fade,edge-33*scale,0,39*scale,Height);
        using var title = new Font("Segoe UI Black", 35, FontStyle.Bold);
        using var tag = Theme.Font(10,FontStyle.Bold);
        using var body = Theme.Font(11);
        void Line(string text, Font font, Color color, int y) =>
            TextRenderer.DrawText(g,text,font,new Point(28,y),color,TextFormatFlags.NoPadding);
        Line("Т У Р Н И Р Ы   А Л Г О Р И Т М О В",tag,Theme.Accent,36);
        Line("SNAKE ARENA",title,Theme.Text,60);
        Line("Выбери стратегии и посмотри, чья змейка",body,Theme.Text,137);
        Line("продержится на поле дольше.",body,Theme.Text,161);
    }
}
