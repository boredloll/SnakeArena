namespace SnakeArena.Core.Game;

// Внешний вид передаётся по сети индексами палитры и шрифта. Значение −1 оставляет цвет участника по умолчанию.
public sealed record SnakeLook(int Body = -1, int Pattern = 0, int Nick = -1, int Typeface = 0)
{
    public static IReadOnlyList<string> Palette { get; } = Array.AsReadOnly(new[]
    {
        "#4FD8B0", "#F5A86C", "#8BA7FF", "#DE8CED", "#FFE170", "#FF7795", "#69D9FF", "#F5F8FF"
    });

    public SnakeLook Safe() => new(
        Body >= 0 && Body < Palette.Count ? Body : -1,
        Pattern is >= 0 and <= 2 ? Pattern : 0,
        Nick >= 0 && Nick < Palette.Count ? Nick : -1,
        Typeface is >= 0 and <= 3 ? Typeface : 0);

    public string BodyHex(string fallback) => Body >= 0 && Body < Palette.Count ? Palette[Body] : fallback;
}
