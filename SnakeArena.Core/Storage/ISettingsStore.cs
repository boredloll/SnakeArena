using SnakeArena.Core.Models;

namespace SnakeArena.Core.Storage;

public interface ISettingsStore
{
    ArenaSettings Load();
    void Save(ArenaSettings settings);
}
