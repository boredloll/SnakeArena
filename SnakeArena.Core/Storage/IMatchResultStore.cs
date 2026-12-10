using SnakeArena.Core.Statistics;

namespace SnakeArena.Core.Storage;

public interface IMatchResultStore
{
    void Save(MatchResult result);
    MatchResult? Get(Guid id);
    IReadOnlyList<MatchResult> List();
}
