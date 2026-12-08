using MeepleOS.BusinessLayer.Services;

namespace MeepleOS.BusinessLayer.Repositories;

public interface IGameSessionRepository
{
    Task<bool> BoardgameExistsAsync(int boardGameId);
    Task<bool> GetLowestScoreWinsAsync(int boardGameId);
    Task<HashSet<int>> GetExistingPlayerIdsAsync(IReadOnlyCollection<int> playerIds);
    Task<HashSet<int>> GetExistingExpansionIdsAsync(int boardGameId, IReadOnlyCollection<int> expansionIds);
    Task<GameSessionResult> AddAsync(int boardGameId, DateOnly playedAt, string? notes,
        IReadOnlyList<SessionPlayerInput> players, IReadOnlySet<int> winnerPlayerIds,
        IReadOnlyCollection<int> expansionIds);
    Task<List<GameSessionResult>> GetAllAsync(int? boardGameId, int? playerId, DateOnly? from, DateOnly? to);
    Task<Dictionary<int, int>> GetPlayCountsByBoardgameAsync();
    Task<Dictionary<int, int>> GetUseCountsByExpansionAsync();
    Task<List<DashboardPlayResult>> GetDashboardPlaysAsync();
    Task<List<GameSessionResult>> GetRecentAsync(int count);
    Task<GameSessionResult?> GetByIdAsync(int id);
    Task<GameSessionResult?> UpdateNotesAsync(int id, string? notes);
    Task<GameSessionResult?> UpdateExpansionsAsync(int id, IReadOnlyCollection<int> expansionIds);
    Task<GameSessionResult?> UpdateAsync(int id, int boardGameId, DateOnly playedAt, string? notes,
        IReadOnlyList<SessionPlayerInput> players, IReadOnlySet<int> winnerPlayerIds,
        IReadOnlyCollection<int> expansionIds);
    Task<bool> DeleteAsync(int id);
}
