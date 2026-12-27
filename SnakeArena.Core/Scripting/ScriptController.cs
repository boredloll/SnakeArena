using SnakeArena.Core.Algorithms;

namespace SnakeArena.Core.Scripting;

// Интерпретатор хранит позицию в программе и состояние циклов между ходами.
public sealed class ScriptController : IAlgorithmController
{
    private readonly ScriptProgram _program;
    private int _instructionPointer;
    private int _forwardRemaining;
    private readonly Stack<(int Instruction, int Remaining)> _loops = new();

    public ScriptController(string name, ScriptProgram program)
    {
        Name = name;
        _program = program;
        ManeuversNearThreats = program.Instructions.Any(instruction => instruction.Operation == ScriptOperation.Escape);
        CollectsNearbyRewards = program.Instructions.Any(instruction =>
            instruction.Operation is ScriptOperation.Collect or ScriptOperation.Grow);
    }

    public string Name { get; }
    internal bool CollectsNearbyRewards { get; }
    internal bool ManeuversNearThreats { get; }
    public int CurrentLine { get; private set; }

    public SnakeCommand Decide(AlgorithmView view)
    {
        // Команда «вперёд(n)» занимает n тиков. Пока есть оставшиеся шаги, новые инструкции не читаются.
        if (_forwardRemaining > 0)
        {
            _forwardRemaining--;
            return SnakeCommand.MoveForward;
        }
        bool restarted = false;
        // За один тик можно обработать до 100 инструкций. Тик заканчивается, когда стратегия возвращает команду движения.
        for (int guard = 0; guard < 100; guard++)
        {
            if (_instructionPointer >= _program.Instructions.Count)
            {
                // После конца программы пробуем читать с начала. Повторный проход без движения завершится ошибкой.
                if (restarted || _program.Instructions.Count == 0)
                    throw new ScriptExecutionException("Нет команды движения");
                restarted = true;
                _instructionPointer = 0;
            }
            var instruction = _program.Instructions[_instructionPointer];
            CurrentLine = instruction.Line;
            switch (instruction.Operation)
            {
                case ScriptOperation.Collect:
                case ScriptOperation.Grow:
                case ScriptOperation.Escape:
                    _instructionPointer++;
                    return RoutePlanner.Choose(view, instruction.Operation);
                case ScriptOperation.Forward:
                    _forwardRemaining = instruction.Argument - 1;
                    _instructionPointer++;
                    return SnakeCommand.MoveForward;
                case ScriptOperation.TurnLeft:
                    _instructionPointer++;
                    return SnakeCommand.TurnLeft;
                case ScriptOperation.TurnRight:
                    _instructionPointer++;
                    return SnakeCommand.TurnRight;
                case ScriptOperation.BranchFalse:
                    _instructionPointer = instruction.Condition!.Evaluate(view)
                        ? _instructionPointer + 1 : instruction.Argument;
                    continue;
                case ScriptOperation.Jump:
                    _instructionPointer = instruction.Argument;
                    continue;
                case ScriptOperation.IfBlocked:
                    _instructionPointer++;
                    if (view.Inspect(view.Direction) is CellKind.Wall or CellKind.Obstacle) return SnakeCommand.TurnRight;
                    continue;
                case ScriptOperation.RepeatStart:
                    _loops.Push((_instructionPointer, instruction.Argument));
                    _instructionPointer++;
                    continue;
                // Возвращаемся к первой команде тела цикла, пока у текущего блока остались повторы.
                case ScriptOperation.RepeatEnd:
                    if (_loops.Count == 0) { _instructionPointer++; continue; }
                    var loop = _loops.Pop();
                    if (--loop.Remaining > 0) { _loops.Push(loop); _instructionPointer = loop.Instruction + 1; }
                    else _instructionPointer++;
                    continue;
            }
        }
        throw new ScriptExecutionException($"Строка {CurrentLine}: превышен лимит команд");
    }
}

internal sealed class ScriptExecutionException(string message) : Exception(message);
