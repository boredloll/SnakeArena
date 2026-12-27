using System.Text.RegularExpressions;

namespace SnakeArena.Core.Scripting;

/// <summary>Безопасный парсер ограниченного языка: пользовательский текст никогда не исполняется как C#.</summary>
public sealed class ScriptParser
{
    private static readonly Regex Forward = new("^впер[её]д\\s*\\(\\s*(\\d+)\\s*\\)$", RegexOptions.IgnoreCase);
    private static readonly Regex Repeat = new("^повторить\\s*\\(\\s*(\\d+)\\s*\\)$", RegexOptions.IgnoreCase);

    public (ScriptProgram? Program, IReadOnlyList<ScriptDiagnostic> Diagnostics) Parse(string source)
    {
        var instructions = new List<ScriptInstruction>();
        var diagnostics = new List<ScriptDiagnostic>();
        // Стек хранит позиции открытых блоков инструкций. Вложенный блок закрывается первым.
        var blocks = new Stack<int>();
        var lines = source.Replace("\r", "").Split('\n');
        for (int index = 0; index < lines.Length; index++)
        {
            var lineNumber = index + 1;
            // Убираем комментарий после # и приводим команду к единому виду, сохраняя исходный номер строки.
            var line = lines[index].Split('#', 2)[0].Trim().ToLowerInvariant();
            if (line.Length == 0) continue;
            var words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (line.Equals("влево", StringComparison.OrdinalIgnoreCase))
                instructions.Add(new(ScriptOperation.TurnLeft, 0, lineNumber));
            else if (line.Equals("вправо", StringComparison.OrdinalIgnoreCase))
                instructions.Add(new(ScriptOperation.TurnRight, 0, lineNumber));
            else if (line == "собирать")
                instructions.Add(new(ScriptOperation.Collect, 0, lineNumber));
            else if (line == "расти")
                instructions.Add(new(ScriptOperation.Grow, 0, lineNumber));
            else if (line == "маневрировать")
                instructions.Add(new(ScriptOperation.Escape, 0, lineNumber));
            else if (words is ["если", "препятствие", "спереди"])
                instructions.Add(new(ScriptOperation.IfBlocked, 0, lineNumber));
            else if (words[0] == "если")
            {
                try
                {
                    var condition = ScriptCondition.Parse(words);
                    blocks.Push(instructions.Count);
                    instructions.Add(new(ScriptOperation.BranchFalse, 0, lineNumber) { Condition = condition });
                }
                catch (FormatException error) { diagnostics.Add(new(lineNumber, error.Message)); }
            }
            else if (line == "иначе")
            {
                if (!blocks.TryPeek(out int start) || instructions[start].Operation != ScriptOperation.BranchFalse)
                {
                    diagnostics.Add(new(lineNumber, "Для «иначе» нужен открытый блок «если … то»."));
                    continue;
                }
                if (start + 1 == instructions.Count) diagnostics.Add(new(lineNumber, "Пустая ветка «если»."));
                blocks.Pop();
                // Ложное условие ведёт в тело ветки «иначе». Из истинной ветки новая команда перехода пропустит «иначе».
                instructions[start] = instructions[start] with { Argument = instructions.Count + 1 };
                blocks.Push(instructions.Count);
                instructions.Add(new(ScriptOperation.Jump, 0, lineNumber));
            }
            else if (line == "конец")
            {
                if (!blocks.TryPop(out int start))
                {
                    diagnostics.Add(new(lineNumber, "Нет открытого блока для «конец»."));
                    continue;
                }
                if (start + 1 == instructions.Count)
                    diagnostics.Add(new(instructions[start].Line, "Добавьте команды внутрь блока."));
                // Для повтора добавляем инструкцию конца цикла. Для условия проставляем адрес перехода за блок.
                if (instructions[start].Operation == ScriptOperation.RepeatStart)
                    instructions.Add(new(ScriptOperation.RepeatEnd, 0, lineNumber));
                else
                    instructions[start] = instructions[start] with { Argument = instructions.Count };
            }
            else if (Forward.Match(line) is { Success: true } forward)
            {
                if (!int.TryParse(forward.Groups[1].Value, out var amount) || amount is < 1 or > 1000)
                    diagnostics.Add(new(lineNumber, "Количество клеток должно быть от 1 до 1000."));
                else instructions.Add(new(ScriptOperation.Forward, amount, lineNumber));
            }
            else if (Repeat.Match(line) is { Success: true } repeat)
            {
                if (!int.TryParse(repeat.Groups[1].Value, out var amount) || amount is < 1 or > 100)
                    diagnostics.Add(new(lineNumber, "Повторение должно быть от 1 до 100 раз."));
                else { blocks.Push(instructions.Count); instructions.Add(new(ScriptOperation.RepeatStart, amount, lineNumber)); }
            }
            else diagnostics.Add(new(lineNumber, "Неизвестная команда. Сверьтесь со справочником."));
        }
        if (diagnostics.Count == 0 && !instructions.Any(i => i.Operation is
            ScriptOperation.Forward or ScriptOperation.TurnLeft or ScriptOperation.TurnRight or
            ScriptOperation.Collect or ScriptOperation.Grow or ScriptOperation.Escape))
            diagnostics.Add(new(1, "Добавьте движение или поворот."));
        foreach (var start in blocks)
            diagnostics.Add(new(instructions[start].Line, "Блок не закрыт командой «конец»."));
        return diagnostics.Count == 0 ? (new ScriptProgram(instructions), diagnostics)
            : (null, diagnostics.OrderBy(d => d.Line).ToArray());
    }
}
