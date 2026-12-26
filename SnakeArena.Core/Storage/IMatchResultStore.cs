using SnakeArena.Core.Statistics;

namespace SnakeArena.Core.Storage;

// Общий контракт записи и чтения результатов для клиента и сервера.
public interface IMatchResultStore
{
    void Save(MatchResult result);
    MatchResult? Get(Guid id);
    IReadOnlyList<MatchResult> List();
}
