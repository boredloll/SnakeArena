namespace SnakeArena.Core.Scripting;

public enum ScriptOperation { Forward, TurnLeft, TurnRight, RepeatStart, RepeatEnd, IfBlocked, BranchFalse, Jump, Collect, Grow, Escape }

// Аргумент зависит от операции и может хранить число шагов, число повторов или позицию перехода.
public sealed record ScriptInstruction(ScriptOperation Operation, int Argument, int Line)
{
    internal ScriptCondition? Condition { get; init; }
}

public sealed class ScriptProgram(IReadOnlyList<ScriptInstruction> instructions)
{
    public IReadOnlyList<ScriptInstruction> Instructions { get; } = instructions;
}
