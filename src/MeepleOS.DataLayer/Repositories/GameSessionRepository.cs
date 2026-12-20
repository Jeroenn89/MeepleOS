using System.Linq.Expressions;
using MeepleOS.BusinessLayer.Repositories;
using MeepleOS.BusinessLayer.Services;
using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.DataLayer.Repositories;

public sealed partial class GameSessionRepository(IDbContextFactory<MeepleDbContext> dbFactory, IAccountContext account) : IGameSessionRepository
{
    public async Task<bool> GetLowestScoreWinsAsync(int boardGameId)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Boardgames
            .Where(x => x.Id == boardGameId &&
                (db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.Id)
                 || db.SessionPlayers.Any(p => p.Player.AccountId == accountId && p.GameSession.BoardGameId == x.Id)))
            .Select(x => x.LowestScoreWins)
            .SingleOrDefaultAsync();
    }

    public async Task<bool> BoardgameExistsAsync(int boardGameId)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.AccountBoardgames.AnyAsync(x => x.AccountId == accountId && x.BoardGameId == boardGameId)
            || await db.SessionPlayers.AnyAsync(x => x.Player.AccountId == accountId && x.GameSession.BoardGameId == boardGameId);
    }

    public async Task<HashSet<int>> GetExistingPlayerIdsAsync(IReadOnlyCollection<int> playerIds)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var ids = playerIds.ToArray();

        return (await db.Players
            .Where(x => ids.Contains(x.Id) && db.AccountPlayers.Any(a => a.AccountId == accountId && a.PlayerId == x.Id))
            .Select(x => x.Id)
            .ToListAsync()).ToHashSet();
    }

    public async Task<HashSet<int>> GetExistingExpansionIdsAsync(int boardGameId, IReadOnlyCollection<int> expansionIds)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!await db.AccountBoardgames.AnyAsync(x => x.AccountId == accountId && x.BoardGameId == boardGameId)
            && !await db.SessionPlayers.AnyAsync(x => x.Player.AccountId == accountId && x.GameSession.BoardGameId == boardGameId))
        {
            return [];
        }

        var ids = expansionIds.ToArray();
        return (await db.GameExpansions.Where(x => x.BoardGameId == boardGameId && ids.Contains(x.Id))
            .Select(x => x.Id).ToListAsync()).ToHashSet();
    }

    public async Task<List<GameSessionResult>> GetAllAsync(int? boardGameId, int? playerId,
        DateOnly? from, DateOnly? to)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        IQueryable<GameSession> query = AccessibleSessions(db, accountId).AsNoTracking();

        if (boardGameId.HasValue)
        {
            query = query.Where(x => x.BoardGameId == boardGameId.Value);
        }

        if (playerId.HasValue)
        {
            query = query.Where(x => x.Players.Any(p => p.PlayerId == playerId.Value));
        }

        if (from.HasValue)
        {
            query = query.Where(x => x.PlayedAt >= from.Value);
        }

        if (to.HasValue)
        {
            query = query.Where(x => x.PlayedAt <= to.Value);
        }

        return await query
            .OrderByDescending(x => x.PlayedAt)
            .ThenByDescending(x => x.Id)
            .Select(SessionResultProjection)
            .ToListAsync();
    }

    public async Task<Dictionary<int, int>> GetPlayCountsByBoardgameAsync()
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await AccessibleSessions(db, accountId).AsNoTracking()
            .GroupBy(session => session.BoardGameId)
            .Select(group => new { BoardGameId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.BoardGameId, row => row.Count);
    }

    public async Task<Dictionary<int, int>> GetUseCountsByExpansionAsync()
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.GameSessionExpansions.AsNoTracking()
            .Where(x => AccessibleSessions(db, accountId).Any(session => session.Id == x.GameSessionId))
            .GroupBy(x => x.GameExpansionId)
            .Select(group => new { ExpansionId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(x => x.ExpansionId, x => x.Count);
    }

    public async Task<List<DashboardPlayResult>> GetDashboardPlaysAsync()
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await AccessibleSessions(db, accountId).AsNoTracking()
            .Select(session => new DashboardPlayResult(session.BoardGameId, session.BoardGame.Name,
                session.PlayedAt, session.Players.Where(player => player.IsWinner)
                    .Select(player => new DashboardWinnerResult(player.PlayerId, player.Player.Name)).ToList()))
            .ToListAsync();
    }

    public async Task<List<GameSessionResult>> GetRecentAsync(int count)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await AccessibleSessions(db, accountId).AsNoTracking()
            .OrderByDescending(x => x.PlayedAt).ThenByDescending(x => x.Id).Take(count)
            .Select(SessionResultProjection)
            .ToListAsync();
    }

    public async Task<GameSessionResult?> GetByIdAsync(int id)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await AccessibleSessions(db, accountId)
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(SessionResultProjection)
            .SingleOrDefaultAsync();
    }

    private static IQueryable<GameSession> AccessibleSessions(MeepleDbContext db, string accountId) =>
        db.GameSessions.Where(x => x.CreatedByAccountId == accountId ||
            (db.AccountGameSessions.Any(a => a.AccountId == accountId && a.GameSessionId == x.Id) &&
             x.Players.Any(p => p.Player.AccountId == accountId)));

    private static async Task LinkPlayersAsync(MeepleDbContext db, IReadOnlyCollection<string> accountIds,
        IReadOnlyCollection<int> playerIds)
    {
        if (accountIds.Count == 0 || playerIds.Count == 0)
        {
            return;
        }

        var existing = (await db.AccountPlayers.AsNoTracking()
            .Where(x => accountIds.Contains(x.AccountId) && playerIds.Contains(x.PlayerId))
            .Select(x => new { x.AccountId, x.PlayerId }).ToListAsync())
            .Select(x => (x.AccountId, x.PlayerId)).ToHashSet();
        foreach (var accountId in accountIds)
        {
            foreach (var playerId in playerIds)
            {
                if (!existing.Contains((accountId, playerId)))
                {
                    db.AccountPlayers.Add(new AccountPlayer { AccountId = accountId, PlayerId = playerId });
                }
            }
        }
    }

    private static readonly Expression<Func<GameSession, GameSessionResult>> SessionResultProjection =
        session => new GameSessionResult(session.Id, session.BoardGameId, session.BoardGame.Name,
            session.PlayedAt, session.Notes,
            session.Players.OrderBy(participant => participant.Position == null)
                .ThenBy(participant => participant.Position)
                .ThenByDescending(participant => participant.Score *
                    (participant.GameSession.BoardGame.LowestScoreWins ? -1 : 1))
                .ThenBy(participant => participant.Id)
                .Select(participant => new SessionPlayerResult(participant.Id, participant.PlayerId,
                    participant.Player.Name, participant.Score, participant.Position, participant.IsWinner))
                .ToList(),
            session.Expansions.OrderBy(expansion => expansion.GameExpansionId)
                .Select(expansion => new GameExpansionResult(expansion.GameExpansion.Id,
                    expansion.GameExpansion.BoardGameId, expansion.GameExpansion.BoardGame.Name,
                    expansion.GameExpansion.Name, expansion.GameExpansion.Description))
                .ToList());

    private static async Task<GameSessionResult> GetByIdAsync(MeepleDbContext db, int id) =>
        await db.GameSessions
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(SessionResultProjection)
            .SingleAsync();
}
