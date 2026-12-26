using SnakeArena.Core.Algorithms;
using SnakeArena.Core.Models;

namespace SnakeArena.Core.Scripting;

// «И» связывает проверки внутри группы. «Или» разделяет группы. Все проверки используют снимок до движения.
internal sealed class ScriptCondition
{
    private readonly List<List<Test>> _groups = [[]];
    private sealed record Test(string Kind, string Side, int Distance, bool Negate)
    {
        public bool Evaluate(AlgorithmView view)
        {
            if (Kind == "встреча") return view.HeadOn != Negate;
            // Преобразуем «слева» и «справа» в направления относительно головы.
            var direction = Side switch
            {
                "слева" => view.Direction.TurnLeft(),
                "справа" => view.Direction.TurnRight(),
                _ => view.Direction
            };
            var cell = view.Inspect(direction, Distance);
            bool matches = Kind switch
            {
                "еда" => cell == CellKind.Food,
                "бонус" => cell == CellKind.Bonus,
                "змейка" => cell == CellKind.Snake,
                "стена" => cell == CellKind.Wall,
                "препятствие" => cell is CellKind.Wall or CellKind.Obstacle,
                "пусто" => cell == CellKind.Empty,
                "свободно" => cell is CellKind.Empty or CellKind.Food or CellKind.Bonus,
                _ => throw new InvalidOperationException()
            };
            return matches != Negate;
        }
    }

    public bool Evaluate(AlgorithmView view) =>
        _groups.Any(group => group.All(test => test.Evaluate(view)));

    public static ScriptCondition Parse(string[] words)
    {
        var result = new ScriptCondition();
        int i = 1;
        string Read() => i < words.Length ? words[i++] : "";
        for (int count = 0; count < 16; count++)
        {
            string kind = Read();
            bool negate = kind == "не";
            if (negate) kind = Read();
            if (kind is not ("еда" or "бонус" or "змейка" or "стена" or "препятствие" or "пусто" or "свободно" or "встреча"))
                throw new FormatException("Укажите тип клетки, например «если еда слева то».");
            var side = kind == "встреча" ? "спереди" : Read();
            if (side is not ("спереди" or "слева" or "справа"))
                throw new FormatException("Укажите направление: спереди, слева или справа.");
            int distance = 1;
            var next = Read();
            if (kind != "встреча" && next != "" && next is not ("и" or "или" or "то"))
            {
                if (!int.TryParse(next, out distance) || distance is < 1 or > 8)
                    throw new FormatException("Расстояние должно быть от 1 до 8 клеток.");
                next = Read();
            }
            result._groups[^1].Add(new Test(kind, side, distance, negate));
            if (next == "то" && i == words.Length) return result;
            if (next == "или") result._groups.Add([]);
            else if (next != "и") throw new FormatException("Ожидается «и», «или» или «то» в конце условия.");
        }
        throw new FormatException("В одном условии допускается до 16 проверок.");
    }
}
