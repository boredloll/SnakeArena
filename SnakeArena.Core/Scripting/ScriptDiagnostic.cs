namespace SnakeArena.Core.Scripting;

public sealed record ScriptDiagnostic(int Line, string Message)
{
    public override string ToString() => $"Строка {Line}: {Message}";
}
