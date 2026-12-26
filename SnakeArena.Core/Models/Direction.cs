namespace SnakeArena.Core.Models;

// Значения перечислены по часовой стрелке, поэтому повороты вычисляются по остатку от деления на четыре.
public enum Direction { Up, Right, Down, Left }

public static class DirectionExtensions
{
    public static Direction TurnLeft(this Direction direction) => (Direction)(((int)direction + 3) % 4);
    public static Direction TurnRight(this Direction direction) => (Direction)(((int)direction + 1) % 4);
    public static GridPoint Offset(this Direction direction) => direction switch
    {
        Direction.Up => new(0, -1),
        Direction.Right => new(1, 0),
        Direction.Down => new(0, 1),
        _ => new(-1, 0)
    };
}
