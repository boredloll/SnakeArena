namespace SnakeArena.Core.Models;

// Координата клетки сравнивается по X и Y. Сложение смещает её на заданное число клеток.
public readonly record struct GridPoint(int X, int Y)
{
    public static GridPoint operator +(GridPoint a, GridPoint b) => new(a.X + b.X, a.Y + b.Y);
}
