using SnakeArena.Core.Algorithms;
using SnakeArena.Core.Models;
using SnakeArena.Core.Scripting;

namespace SnakeArena.Core.Game;

public sealed record Participant(string Name, string ColorHex, IAlgorithmController Controller, SnakeLook? Look = null);

// Движок хранит состояние арены и применяет одни и те же правила в локальной и сетевой игре.
public sealed class GameEngine
{
    internal const string EqualHeads = "Лобовое столкновение · равная длина";
    private const string ShorterHead = "Лобовое столкновение · короче соперника";
    private readonly ArenaSettings _settings;
    private readonly Random _random;
    private readonly List<(SnakeState Snake, IAlgorithmController Controller)> _players = [];
    private readonly HashSet<GridPoint> _obstacles;
    private readonly HashSet<GridPoint> _food;
    private readonly HashSet<GridPoint> _bonuses;
    private readonly bool _finishWhenOneRemains;
    private readonly bool _unlimited;

    public GameEngine(ArenaSettings settings, IReadOnlyList<Participant> participants, bool unlimited = false)
    {
        if (settings.Error is { } error) throw new ArgumentException(error, nameof(settings));
        _settings = settings.Copy();
        _unlimited = unlimited;
        _finishWhenOneRemains = participants.Count > 1;
        if (participants.Count != _settings.ParticipantCount)
            throw new ArgumentException("Число участников не совпадает с настройками.", nameof(participants));

        _random = new Random(_settings.Seed);
        _obstacles = [.. _settings.Obstacles];
        _food = [.. _settings.Food];
        _bonuses = [.. _settings.Bonuses];

        var starts = _settings.Starts();
        Direction[] directions = [Direction.Right, Direction.Left, Direction.Down, Direction.Up];
        for (int i = 0; i < participants.Count; i++)
        {
            var p = participants[i];
            if (string.IsNullOrWhiteSpace(p.Name) || p.Controller is null)
                throw new ArgumentException("У каждого участника должны быть имя и алгоритм.");
            _players.Add((new SnakeState(Guid.NewGuid(), p.Name, p.Look?.BodyHex(p.ColorHex) ?? p.ColorHex, p.Controller.Name,
                starts[i], directions[i]) { Look = p.Look?.Safe() }, p.Controller));
        }

        // Стартовые клетки, препятствия, еда и бонусы не должны пересекаться.
        foreach (var point in starts.Take(participants.Count))
        {
            _food.Remove(point);
            _bonuses.Remove(point);
        }
        _food.ExceptWith(_obstacles);
        _bonuses.ExceptWith(_obstacles);
        _bonuses.ExceptWith(_food);
        while (_food.Count < 3 && TryRandomEmpty(out var point)) _food.Add(point);
        if (_bonuses.Count == 0 && TryRandomEmpty(out var bonus)) _bonuses.Add(bonus);
    }

    public int Tick { get; private set; }
    public int MaxTicks => _unlimited ? 0 : _settings.MaxTicks;
    public bool IsFinished { get; private set; }
    public event EventHandler<GameSnapshot>? Updated;

    // Копии коллекций фиксируют состояние поля на конкретном тике для интерфейса, сети и повтора.
    public GameSnapshot Snapshot() => new(
        _settings.Width, _settings.Height, Tick, IsFinished,
        _obstacles.ToArray(), _food.ToArray(), _bonuses.ToArray(),
        _players.Select(p =>
        {
            var s = p.Snake;
            return new SnakeSnapshot(s.Id, s.Name, s.ColorHex, s.AlgorithmName,
                s.Body.ToArray(), s.Direction, s.Score, s.TicksSurvived,
                s.FoodEaten, s.BonusesCollected, s.IsActive, s.EliminationReason, s.Look);
        }).ToArray());

    public GameSnapshot Step()
    {
        if (IsFinished) return Snapshot();

        // Все стратегии видят одно и то же поле до перемещения любой змейки.
        var moving = _players.Where(p => p.Snake.IsActive).ToArray();
        var cells = BuildCells();
        var players = moving.Select(p => (p.Snake.Head, p.Snake.Direction, p.Snake.Length)).ToArray();
        var heads = moving.ToDictionary(p => p.Snake.Head, p => p.Snake);
        bool HeadOn(SnakeState snake)
        {
            var step = snake.Direction.Offset();
            var target = snake.Head + step;
            // Соседние головы меняются клетками, а через одну свободную клетку претендуют на общую цель.
            if (!heads.TryGetValue(target, out var other))
            {
                if (!Inside(target) || cells[target.X, target.Y] is CellKind.Obstacle or CellKind.Snake)
                    return false;
                if (!heads.TryGetValue(target + step, out other)) return false;
            }
            return other.Direction == snake.Direction.TurnLeft().TurnLeft();
        }
        // Сначала собираем направления и цели всех змей. Ошибка стратегии выводит из игры только её участника.
        var intents = new Dictionary<Guid, (GridPoint Target, Direction Direction)>();
        foreach (var (snake, controller) in moving)
        {
            try
            {
                var view = new AlgorithmView(cells, snake.Head, snake.Direction, Tick, HeadOn(snake), players, snake.Body);
                var threatMove = controller is ScriptController { ManeuversNearThreats: true }
                    ? RoutePlanner.ChooseThreatResponse(view)
                    : null;
                var rewardMove = threatMove is null &&
                    controller is ScriptController { CollectsNearbyRewards: true }
                    ? RoutePlanner.ChooseNearbyReward(view)
                    : null;
                var command = threatMove ?? rewardMove ?? controller.Decide(view);
                var direction = command switch
                {
                    SnakeCommand.MoveForward => snake.Direction,
                    SnakeCommand.TurnLeft => snake.Direction.TurnLeft(),
                    SnakeCommand.TurnRight => snake.Direction.TurnRight(),
                    _ => throw new InvalidOperationException("Недопустимая команда алгоритма.")
                };
                intents[snake.Id] = (snake.Head + direction.Offset(), direction);
            }
            catch (SnakeArena.Core.Scripting.ScriptExecutionException error)
            {
                Eliminate(snake, error.Message);
            }
            catch (Exception)
            {
                Eliminate(snake, "Ошибка алгоритма");
            }
        }

        // Лобовое столкновение происходит при обмене клетками голов или при движении в общую клетку.
        // Для столкновений действует занятость клеток на начало тика, включая хвосты и тела выбывших на этом ходу змеек.
        var contests = new Dictionary<GridPoint, List<SnakeState>>();
        foreach (var (snake, _) in moving)
        {
            if (!intents.TryGetValue(snake.Id, out var intent)) continue;
            var target = intent.Target;
            if (!Inside(target)) Eliminate(snake, "Столкновение со стеной");
            else if (_obstacles.Contains(target)) Eliminate(snake, "Столкновение с препятствием");
            else if (heads.TryGetValue(target, out var other) &&
                     intents.TryGetValue(other.Id, out var opposite) && opposite.Target == snake.Head)
            {
                if (snake.Length <= other.Length)
                    Eliminate(snake, snake.Length == other.Length ? EqualHeads : ShorterHead);
            }
            else if (cells[target.X, target.Y] == CellKind.Snake)
                Eliminate(snake, snake.Body.Contains(target) ? "Столкновение с собой" : "Столкновение с телом");
            else
            {
                if (!contests.TryGetValue(target, out var group)) contests[target] = group = [];
                group.Add(snake);
            }
        }

        // В споре за одну клетку проходит единственная самая длинная змейка. При равной максимальной длине выбывают все претенденты.
        foreach (var group in contests.Values.Where(group => group.Count > 1))
        {
            int longest = group.Max(s => s.Length);
            bool tied = group.Count(s => s.Length == longest) > 1;
            foreach (var snake in group)
            {
                if (snake.Length < longest) Eliminate(snake, ShorterHead);
                else if (tied) Eliminate(snake, EqualHeads);
            }
        }

        // Только после проверки столкновений выжившие перемещаются и получают очки. Длина растёт при подборе еды.
        foreach (var (snake, _) in _players.Where(p => p.Snake.IsActive))
        {
            var intent = intents[snake.Id];
            snake.Direction = intent.Direction;
            bool ate = _food.Remove(intent.Target);
            bool bonus = _bonuses.Remove(intent.Target);
            snake.Move(intent.Target, ate);
            snake.TicksSurvived++;
            if (ate) { snake.FoodEaten++; snake.Score += 10; }
            if (bonus) { snake.BonusesCollected++; snake.Score += 25; }
        }

        Tick++;
        while (_food.Count < 3 && TryRandomEmpty(out var point)) _food.Add(point);
        if (_bonuses.Count == 0 && TryRandomEmpty(out var newBonus)) _bonuses.Add(newBonus);
        int remaining = _players.Count(p => p.Snake.IsActive);
        if (remaining <= (_finishWhenOneRemains ? 1 : 0) || (!_unlimited && Tick >= _settings.MaxTicks))
        {
            IsFinished = true;
            foreach (var (snake, _) in _players.Where(p => p.Snake.IsActive))
                snake.EliminationReason = _finishWhenOneRemains && remaining == 1 ? "Победитель" : "Лимит тиков";
        }

        var snapshot = Snapshot();
        Updated?.Invoke(this, snapshot);
        return snapshot;
    }

    private CellKind[,] BuildCells()
    {
        var cells = new CellKind[_settings.Width, _settings.Height];
        foreach (var p in _food) cells[p.X, p.Y] = CellKind.Food;
        foreach (var p in _bonuses) cells[p.X, p.Y] = CellKind.Bonus;
        foreach (var p in _obstacles) cells[p.X, p.Y] = CellKind.Obstacle;
        foreach (var p in _players.Where(x => x.Snake.IsActive).SelectMany(x => x.Snake.Body)) cells[p.X, p.Y] = CellKind.Snake;
        return cells;
    }

    // Предметы появляются на случайной свободной клетке внутри поля. На его внешнем ряду новые предметы не размещаются.
    private bool TryRandomEmpty(out GridPoint point)
    {
        var empty = new List<GridPoint>();
        var snakes = _players.Where(p => p.Snake.IsActive).SelectMany(p => p.Snake.Body).ToHashSet();
        for (int y = 1; y < _settings.Height - 1; y++)
        for (int x = 1; x < _settings.Width - 1; x++)
        {
            var p = new GridPoint(x, y);
            if (!_obstacles.Contains(p) && !_food.Contains(p) && !_bonuses.Contains(p) && !snakes.Contains(p))
                empty.Add(p);
        }
        if (empty.Count == 0) { point = default; return false; }
        point = empty[_random.Next(empty.Count)];
        return true;
    }

    private bool Inside(GridPoint point) => point.X >= 0 && point.X < _settings.Width &&
        point.Y >= 0 && point.Y < _settings.Height;

    private static void Eliminate(SnakeState snake, string reason)
    {
        snake.IsActive = false;
        snake.EliminationReason = reason;
    }
}
