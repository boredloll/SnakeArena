using SnakeArena.Core.Models;

namespace SnakeArena.Core.Storage;

// Интерфейс отделяет загрузку и сохранение настроек от способа хранения.
public interface ISettingsStore
{
    ArenaSettings Load();
    void Save(ArenaSettings settings);
}
