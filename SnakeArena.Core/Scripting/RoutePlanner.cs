using SnakeArena.Core.Algorithms;
using SnakeArena.Core.Models;

namespace SnakeArena.Core.Scripting;

// Команды «собирать», «расти» и «маневрировать» оценивают доступное пространство и награды для каждого первого шага.
internal static class RoutePlanner
{
    private static readonly GridPoint[] Steps = [new(0, -1), new(1, 0), new(0, 1), new(-1, 0)];

    public static SnakeCommand Choose(AlgorithmView view, ScriptOperation mode) =>
        (mode switch
        {
            ScriptOperation.Escape => ChooseThreatResponse(view),
            ScriptOperation.Collect => ChooseNearbyReward(view),
            _ => ChooseRoute(view, mode)
        }) ?? SnakeCommand.MoveForward;

    public static SnakeCommand? ChooseNearbyReward(AlgorithmView view)
    {
        var visibleRewards = view.NearbyCells
            .Where(cell => cell.Kind is CellKind.Food or CellKind.Bonus)
            .ToDictionary(cell => cell.Position, cell => cell.Kind);
        return visibleRewards.Count == 0 ? null : ChooseRoute(view, ScriptOperation.Collect, visibleRewards);
    }

    public static SnakeCommand? ChooseThreatResponse(AlgorithmView view)
    {
        var next = view.Head + view.Direction.Offset();
        return view.NearbyThreats.Any(threat => threat.Position == next)
            ? ChooseRoute(view, ScriptOperation.Escape, rejectRivalTargets: true)
            : null;
    }

    private static SnakeCommand? ChooseRoute(AlgorithmView view, ScriptOperation mode,
        IReadOnlyDictionary<GridPoint, CellKind>? visibleRewards = null, bool rejectRivalTargets = false)
    {
        int length = view.Players.First(p => p.Head == view.Head).Length;
        SnakeCommand? best = null;
        int bestScore = int.MinValue;
        var rewardRoutes = new Dictionary<GridPoint, (CellKind Kind, int Distance, SnakeCommand Move)>();
        // При равных оценках приоритет у движения прямо, затем влево и вправо. Разворот не рассматривается.
        Consider(view.Direction, SnakeCommand.MoveForward);
        Consider(view.Direction.TurnLeft(), SnakeCommand.TurnLeft);
        Consider(view.Direction.TurnRight(), SnakeCommand.TurnRight);
        if (visibleRewards is not null && rewardRoutes.Count > 0)
        {
            int shortestDistance = rewardRoutes.Values.Min(route => route.Distance);
            var nearest = rewardRoutes.Values.Where(route => route.Distance == shortestDistance).ToArray();
            foreach (var route in nearest)
                if (route.Kind == CellKind.Bonus) return route.Move;
            return nearest.Length == 1 ? nearest[0].Move : null;
        }
        return best;

        void Consider(Direction direction, SnakeCommand command)
        {
            var target = view.Head + direction.Offset();
            if (!Open(view.At(target))) return;
            List<(GridPoint Position, CellKind Kind, int Distance)>? nearbyRewards = visibleRewards is null ? null : [];
            int score = Explore(view, target, length, mode, visibleRewards, nearbyRewards);
            if (score == int.MinValue) return;
            // Снижаем оценку клетки, если в неё может попасть голова соперника такой же длины или длиннее.
            foreach (var rival in view.Players)
            {
                if (rival.Head == view.Head || rival.Length < length) continue;
                if (target == rival.Head + rival.Direction.Offset() ||
                    target == rival.Head + rival.Direction.TurnLeft().Offset() ||
                    target == rival.Head + rival.Direction.TurnRight().Offset())
                {
                    if (visibleRewards is not null || rejectRivalTargets) return;
                    score -= 100_000;
                    break;
                }
            }
            if (nearbyRewards is not null)
            {
                foreach (var (position, kind, distance) in nearbyRewards)
                    if (!rewardRoutes.TryGetValue(position, out var route) || distance < route.Distance)
                        rewardRoutes[position] = (kind, distance, command);
                return;
            }
            if (score <= bestScore) return;
            bestScore = score;
            best = command;
        }
    }

    private static bool Open(CellKind cell) => cell is CellKind.Empty or CellKind.Food or CellKind.Bonus;

    // Для каждого допустимого первого шага выполняется отдельный поиск в ширину.
    // Голова и хвост остаются занятыми, как при проверке столкновений в движке.
    private static int Explore(AlgorithmView view, GridPoint start, int length, ScriptOperation mode,
        IReadOnlyDictionary<GridPoint, CellKind>? visibleRewards,
        List<(GridPoint Position, CellKind Kind, int Distance)>? nearbyRewards)
    {
        // Поле ограничено 80 × 60 клетками. Каждая клетка добавляется в очередь не больше одного раза.
        int size = view.Width * view.Height;
        Span<int> queue = stackalloc int[size];
        Span<bool> seen = stackalloc bool[size];
        seen.Clear();
        queue[0] = start.Y * view.Width + start.X;
        seen[queue[0]] = true;
        int read = 0, count = 1, exits = 0, reward = 0;
        for (int distance = 1; read < count; distance++)
        {
            // Клетки до этой границы находятся на одинаковом расстоянии от головы.
            int end = count;
            while (read < end)
            {
                int index = queue[read++];
                var p = new GridPoint(index % view.Width, index / view.Width);
                if (visibleRewards is not null)
                {
                    if (visibleRewards.TryGetValue(p, out var kind))
                        nearbyRewards!.Add((p, kind, distance));
                }
                else
                {
                    int value = view.At(p) switch
                    {
                        CellKind.Food => mode == ScriptOperation.Grow ? 40 : 10,
                        CellKind.Bonus => mode == ScriptOperation.Grow ? 5 : 25,
                        _ => 0
                    };
                    reward = Math.Max(reward, value * 1000 / distance);
                }
                foreach (var step in Steps)
                {
                    var next = p + step;
                    if (!Open(view.At(next))) continue;
                    int id = next.Y * view.Width + next.X;
                    if (seen[id]) continue;
                    seen[id] = true;
                    queue[count++] = id;
                }
            }
            if (distance == 1) exits = count - 1;
        }

        // Тесный участок получает штраф, который перевешивает даже награду в соседней клетке.
        int risk = count < length + 2 ? 50_000 : 0;
        if (exits == 0) risk += 5_000;
        if (nearbyRewards is not null && (nearbyRewards.Count == 0 || risk != 0)) return int.MinValue;
        return mode == ScriptOperation.Escape
            ? count * 5 + exits * 500 - risk
            : reward + exits * 3 + Math.Min(count, 100) - risk;
    }
}
