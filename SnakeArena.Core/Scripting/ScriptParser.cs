using System.Text.RegularExpressions;

namespace SnakeArena.Core.Scripting;

/// <summary>Безопасный парсер ограниченного языка: пользовательский текст никогда не исполняется как C#.</summary>
public sealed class ScriptParser
{
    private static readonly Regex Forward = new("^вперед\\s*\\(\\s*(\\d+)\\s*\\)$", RegexOptions.IgnoreCase);
    private static readonly Regex Repeat = new("^повторить\\s*\\(\\s*(\\d+)\\s*\\)$", RegexOptions.IgnoreCase);

    public (ScriptProgram? Program, IReadOnlyList<ScriptDiagnostic> Diagnostics) Parse(string source)
    {
        var instructions = new List<ScriptInstruction>();
        var diagnostics = new List<ScriptDiagnostic>();
        var repeats = new Stack<int>();
        var lines = source.Replace("\r", "").Split('\n');
        for (int index = 0; index < lines.Length; index++)
        {
            var lineNumber = index + 1;
            var line = lines[index].Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            if (line.Equals("влево", StringComparison.OrdinalIgnoreCase))
                instructions.Add(new(ScriptOperation.TurnLeft, 0, lineNumber));
            else if (line.Equals("вправо", StringComparison.OrdinalIgnoreCase))
                instructions.Add(new(ScriptOperation.TurnRight, 0, lineNumber));
            else if (line.Equals("если препятствие спереди", StringComparison.OrdinalIgnoreCase))
                instructions.Add(new(ScriptOperation.IfBlocked, 0, lineNumber));
            else if (line.Equals("конец", StringComparison.OrdinalIgnoreCase))
            {
                if (repeats.Count == 0) diagnostics.Add(new(lineNumber, "Нет открытого цикла для команды «конец»."));
                else
                {
                    repeats.Pop();
                    instructions.Add(new(ScriptOperation.RepeatEnd, 0, lineNumber));
                }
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
                else { repeats.Push(lineNumber); instructions.Add(new(ScriptOperation.RepeatStart, amount, lineNumber)); }
            }
            else diagnostics.Add(new(lineNumber, "Неизвестная команда. Используйте «вперед(n)», «влево», «вправо», «повторить(n)», «конец»."));
        }
        foreach (var line in repeats) diagnostics.Add(new(line, "Цикл не закрыт командой «конец»."));
        return diagnostics.Count == 0 ? (new ScriptProgram(instructions), diagnostics) : (null, diagnostics);
    }
}
