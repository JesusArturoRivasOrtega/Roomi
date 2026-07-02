using Roomi.Data.Models;

namespace Roomi.Core.Services;

public interface IGameService
{
    Task<List<GameModel>> GetAllGamesAsync();
    Task<List<GameModel>> GetActiveGamesAsync();
    Task<GameModel?> GetGameByIdAsync(string gameId);
    Task<GameModel?> GetGameBySlugAsync(string slug);
    Task<bool> CreateGameAsync(GameModel game);
    Task<bool> UpdateGameAsync(GameModel game);
    Task<bool> SetGameActiveAsync(string gameId, bool isActive);
    Task<bool> DeleteGameAsync(string gameId);
    Task SeedInitialGamesAsync();
}
