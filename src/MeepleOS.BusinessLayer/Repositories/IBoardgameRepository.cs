using MeepleOS.BusinessLayer.Services;

namespace MeepleOS.BusinessLayer.Repositories;

public interface IBoardgameRepository
{
    Task<BoardgameResult> AddAsync(string name, int minPlayers, int? maxPlayers, int estimatedMinutes, bool lowestScoreWins);
    Task<List<BoardgameResult>> GetAllAsync();
    Task<List<BoardgameResult>> GetCollectionAsync();
    Task<BoardgameResult?> FindInCatalogAsync(string name);
    Task<BoardgameResult?> AddToCollectionAsync(int id);
    Task<BoardgameResult?> RemoveFromCollectionAsync(int id);
    Task<BoardgameResult?> GetByIdAsync(int id);
    Task<BoardgameResult?> UpdateAsync(int id, string name, int minPlayers, int? maxPlayers, int estimatedMinutes, bool lowestScoreWins);
    Task<bool> DeleteAsync(int id);
    Task<bool> HasSessionsAsync(int id);
    Task<bool> HasExpansionsAsync(int id);
}
