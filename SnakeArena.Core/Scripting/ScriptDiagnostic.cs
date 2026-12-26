namespace SnakeArena.Core.Scripting;

// Диагностика хранит номер строки исходного текста, начиная с единицы.
public sealed record ScriptDiagnostic(int Line, string Message)
{
    public override string ToString() => $"Строка {Line}: {Message}";
}
