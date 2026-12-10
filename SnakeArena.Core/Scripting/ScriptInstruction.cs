namespace SnakeArena.Core.Scripting;

public enum ScriptOperation { Forward, TurnLeft, TurnRight, RepeatStart, RepeatEnd, IfBlocked }

public sealed record ScriptInstruction(ScriptOperation Operation, int Argument, int Line);

public sealed class ScriptProgram(IReadOnlyList<ScriptInstruction> instructions)
{
    public IReadOnlyList<ScriptInstruction> Instructions { get; } = instructions;
}
