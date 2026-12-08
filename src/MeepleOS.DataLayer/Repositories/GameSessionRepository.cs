using MeepleOS.BusinessLayer.Repositories;
using MeepleOS.BusinessLayer.Services;
using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.DataLayer.Repositories;

public sealed class GameSessionRepository(IDbContextFactory<MeepleDbContext> dbFactory, IAccountContext account) : IGameSessionRepository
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
            && !await db.SessionPlayers.AnyAsync(x => x.Player.AccountId == accountId && x.GameSession.BoardGameId == boardGameId)) return [];
        var ids = expansionIds.ToArray();
        return (await db.GameExpansions.Where(x => x.BoardGameId == boardGameId && ids.Contains(x.Id))
            .Select(x => x.Id).ToListAsync()).ToHashSet();
    }

    public async Task<GameSessionResult> AddAsync(int boardGameId, DateOnly playedAt, string? notes,
        IReadOnlyList<SessionPlayerInput> players, IReadOnlySet<int> winnerPlayerIds,
        IReadOnlyCollection<int> expansionIds)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!await db.AccountBoardgames.AnyAsync(x => x.AccountId == accountId && x.BoardGameId == boardGameId)
            && !await db.SessionPlayers.AnyAsync(x => x.Player.AccountId == accountId && x.GameSession.BoardGameId == boardGameId))
            throw new UnauthorizedAccessException("Het bordspel is niet beschikbaar.");
        var playerIds = players.Select(x => x.PlayerId).ToArray();
        if (await db.AccountPlayers.CountAsync(x => x.AccountId == accountId && playerIds.Contains(x.PlayerId)) != playerIds.Length)
            throw new UnauthorizedAccessException("Een of meer spelers zijn niet beschikbaar.");
        var expansionIdArray = expansionIds.ToArray();
        if (await db.GameExpansions.CountAsync(x => x.BoardGameId == boardGameId && expansionIdArray.Contains(x.Id))
            != expansionIdArray.Length)
            throw new ArgumentException("Een of meer uitbreidingen horen niet bij dit bordspel.", nameof(expansionIds));
        var session = new GameSession
        {
            BoardGameId = boardGameId,
            PlayedAt = playedAt,
            Notes = notes,
            CreatedByAccountId = accountId,
            Players = players.Select(x => new SessionPlayer
            {
                PlayerId = x.PlayerId,
                Score = x.Score,
                Position = x.Position,
                IsWinner = winnerPlayerIds.Contains(x.PlayerId)
            }).ToList(),
            Expansions = expansionIds.Select(id => new GameSessionExpansion { GameExpansionId = id }).ToList()
        };

        db.GameSessions.Add(session);
        db.AccountGameSessions.Add(new AccountGameSession { AccountId = accountId, GameSession = session });
        var linkedAccounts = await db.Players.Where(x => playerIds.Contains(x.Id) && x.AccountId != null)
            .Select(x => x.AccountId!).Distinct().ToListAsync();
        foreach (var linkedId in linkedAccounts.Where(x => x != accountId))
        {
            db.AccountGameSessions.Add(new AccountGameSession { AccountId = linkedId, GameSession = session });
            foreach (var playerId in playerIds)
                if (!await db.AccountPlayers.AnyAsync(x => x.AccountId == linkedId && x.PlayerId == playerId))
                    db.AccountPlayers.Add(new AccountPlayer { AccountId = linkedId, PlayerId = playerId });
        }
        await db.SaveChangesAsync();

        return await GetByIdAsync(db, session.Id);
    }

    public async Task<List<GameSessionResult>> GetAllAsync(int? boardGameId, int? playerId,
        DateOnly? from, DateOnly? to)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        IQueryable<GameSession> query = AccessibleSessions(db, accountId).AsNoTracking();

        if (boardGameId.HasValue)
            query = query.Where(x => x.BoardGameId == boardGameId.Value);

        if (playerId.HasValue)
            query = query.Where(x => x.Players.Any(p => p.PlayerId == playerId.Value));

        if (from.HasValue)
            query = query.Where(x => x.PlayedAt >= from.Value);

        if (to.HasValue)
            query = query.Where(x => x.PlayedAt <= to.Value);

        return await query
            .OrderByDescending(x => x.PlayedAt)
            .ThenByDescending(x => x.Id)
            .Select(x => new GameSessionResult(x.Id, x.BoardGameId, x.BoardGame.Name,
                x.PlayedAt, x.Notes, x.Players.OrderBy(p => p.Position == null)
                    .ThenBy(p => p.Position)
                    .ThenByDescending(p => p.Score * (p.GameSession.BoardGame.LowestScoreWins ? -1 : 1)).ThenBy(p => p.Id)
                    .Select(p => new SessionPlayerResult(p.Id, p.PlayerId, p.Player.Name,
                        p.Score, p.Position, p.IsWinner)).ToList(),
                x.Expansions.OrderBy(e => e.GameExpansionId)
                    .Select(e => new GameExpansionResult(e.GameExpansion.Id, e.GameExpansion.BoardGameId,
                        e.GameExpansion.BoardGame.Name, e.GameExpansion.Name, e.GameExpansion.Description)).ToList()))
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
            .Select(x => new GameSessionResult(x.Id, x.BoardGameId, x.BoardGame.Name,
                x.PlayedAt, x.Notes, x.Players.OrderBy(p => p.Position == null)
                    .ThenBy(p => p.Position)
                    .ThenByDescending(p => p.Score * (p.GameSession.BoardGame.LowestScoreWins ? -1 : 1)).ThenBy(p => p.Id)
                    .Select(p => new SessionPlayerResult(p.Id, p.PlayerId, p.Player.Name,
                        p.Score, p.Position, p.IsWinner)).ToList(),
                x.Expansions.OrderBy(e => e.GameExpansionId)
                    .Select(e => new GameExpansionResult(e.GameExpansion.Id, e.GameExpansion.BoardGameId,
                        e.GameExpansion.BoardGame.Name, e.GameExpansion.Name, e.GameExpansion.Description)).ToList()))
            .ToListAsync();
    }

    public async Task<GameSessionResult?> GetByIdAsync(int id)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await AccessibleSessions(db, accountId)
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new GameSessionResult(x.Id, x.BoardGameId, x.BoardGame.Name,
                x.PlayedAt, x.Notes, x.Players.OrderBy(p => p.Position == null)
                    .ThenBy(p => p.Position)
                    .ThenByDescending(p => p.Score * (p.GameSession.BoardGame.LowestScoreWins ? -1 : 1)).ThenBy(p => p.Id)
                    .Select(p => new SessionPlayerResult(p.Id, p.PlayerId, p.Player.Name,
                        p.Score, p.Position, p.IsWinner)).ToList(),
                x.Expansions.OrderBy(e => e.GameExpansionId)
                    .Select(e => new GameExpansionResult(e.GameExpansion.Id, e.GameExpansion.BoardGameId,
                        e.GameExpansion.BoardGame.Name, e.GameExpansion.Name, e.GameExpansion.Description)).ToList()))
            .SingleOrDefaultAsync();
    }

    public async Task<GameSessionResult?> UpdateNotesAsync(int id, string? notes)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var updated = await AccessibleSessions(db, accountId).Where(x => x.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Notes, notes));
        return updated == 0 ? null : await GetByIdAsync(db, id);
    }

    public async Task<GameSessionResult?> UpdateExpansionsAsync(int id, IReadOnlyCollection<int> expansionIds)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var session = await AccessibleSessions(db, accountId).Include(x => x.Expansions)
            .SingleOrDefaultAsync(x => x.Id == id);
        if (session is null) return null;

        var requested = expansionIds.ToHashSet();
        if (await db.GameExpansions.CountAsync(x => x.BoardGameId == session.BoardGameId && requested.Contains(x.Id)) != requested.Count)
            throw new ArgumentException("Een of meer uitbreidingen horen niet bij dit bordspel.", nameof(expansionIds));

        db.GameSessionExpansions.RemoveRange(session.Expansions.Where(x => !requested.Contains(x.GameExpansionId)));
        var linked = session.Expansions.Select(x => x.GameExpansionId).ToHashSet();
        foreach (var expansionId in requested.Except(linked))
            db.GameSessionExpansions.Add(new GameSessionExpansion { GameSessionId = id, GameExpansionId = expansionId });
        await db.SaveChangesAsync();
        return await GetByIdAsync(db, id);
    }

    public async Task<GameSessionResult?> UpdateAsync(int id, int boardGameId, DateOnly playedAt, string? notes,
        IReadOnlyList<SessionPlayerInput> players, IReadOnlySet<int> winnerPlayerIds,
        IReadOnlyCollection<int> expansionIds)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var session = await AccessibleSessions(db, accountId).Include(x => x.Players).Include(x => x.Expansions)
            .SingleOrDefaultAsync(x => x.Id == id);

        if (session is null)
            return null;

        if (!await db.AccountBoardgames.AnyAsync(x => x.AccountId == accountId && x.BoardGameId == boardGameId)
            && !await db.SessionPlayers.AnyAsync(x => x.Player.AccountId == accountId && x.GameSession.BoardGameId == boardGameId))
            throw new ArgumentException("Het bordspel bestaat niet.", nameof(boardGameId));

        var ids = players.Select(x => x.PlayerId).ToArray();
        if (await db.AccountPlayers.CountAsync(x => x.AccountId == accountId && ids.Contains(x.PlayerId)) != ids.Length)
            throw new ArgumentException("Een of meer deelnemers bestaan niet.", nameof(players));

        var expansionIdArray = expansionIds.ToArray();
        if (await db.GameExpansions.CountAsync(x => x.BoardGameId == boardGameId && expansionIdArray.Contains(x.Id))
            != expansionIdArray.Length)
            throw new ArgumentException("Een of meer uitbreidingen horen niet bij dit bordspel.", nameof(expansionIds));

        session.BoardGameId = boardGameId;
        session.PlayedAt = playedAt;
        session.Notes = notes;
        db.SessionPlayers.RemoveRange(session.Players);
        db.GameSessionExpansions.RemoveRange(session.Expansions);
        await db.SaveChangesAsync();

        session.Players = players.Select(x => new SessionPlayer
        {
            PlayerId = x.PlayerId,
            Score = x.Score,
            Position = x.Position,
            IsWinner = winnerPlayerIds.Contains(x.PlayerId)
        }).ToList();
        session.Expansions = expansionIds.Select(expansionId => new GameSessionExpansion
        {
            GameExpansionId = expansionId
        }).ToList();
        var linkedAccountIds = (await db.Players.Where(x => ids.Contains(x.Id) && x.AccountId != null)
            .Select(x => x.AccountId!).Distinct().ToListAsync()).ToHashSet();
        if (session.CreatedByAccountId is { } creatorId)
            linkedAccountIds.Add(creatorId);
        var existingLinks = await db.AccountGameSessions.Where(x => x.GameSessionId == id).ToListAsync();
        db.AccountGameSessions.RemoveRange(existingLinks.Where(x => !linkedAccountIds.Contains(x.AccountId)));
        foreach (var linkedId in linkedAccountIds.Where(x => existingLinks.All(a => a.AccountId != x)))
            db.AccountGameSessions.Add(new AccountGameSession { AccountId = linkedId, GameSessionId = id });
        foreach (var linkedId in linkedAccountIds)
        {
            foreach (var playerId in ids)
                if (!await db.AccountPlayers.AnyAsync(x => x.AccountId == linkedId && x.PlayerId == playerId))
                    db.AccountPlayers.Add(new AccountPlayer { AccountId = linkedId, PlayerId = playerId });
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return await GetByIdAsync(db, id);
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var session = await db.GameSessions.SingleOrDefaultAsync(x => x.Id == id && x.CreatedByAccountId == accountId);

        if (session is null)
            return false;

        db.GameSessions.Remove(session);
        await db.SaveChangesAsync();

        return true;
    }

    private static IQueryable<GameSession> AccessibleSessions(MeepleDbContext db, string accountId) =>
        db.GameSessions.Where(x => x.CreatedByAccountId == accountId ||
            (db.AccountGameSessions.Any(a => a.AccountId == accountId && a.GameSessionId == x.Id) &&
             x.Players.Any(p => p.Player.AccountId == accountId)));

    private static async Task<GameSessionResult> GetByIdAsync(MeepleDbContext db, int id) =>
        await db.GameSessions
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new GameSessionResult(x.Id, x.BoardGameId, x.BoardGame.Name,
                x.PlayedAt, x.Notes, x.Players.OrderBy(p => p.Position == null)
                    .ThenBy(p => p.Position)
                    .ThenByDescending(p => p.Score * (p.GameSession.BoardGame.LowestScoreWins ? -1 : 1)).ThenBy(p => p.Id)
                    .Select(p => new SessionPlayerResult(p.Id, p.PlayerId, p.Player.Name,
                        p.Score, p.Position, p.IsWinner)).ToList(),
                x.Expansions.OrderBy(e => e.GameExpansionId)
                    .Select(e => new GameExpansionResult(e.GameExpansion.Id, e.GameExpansion.BoardGameId,
                        e.GameExpansion.BoardGame.Name, e.GameExpansion.Name, e.GameExpansion.Description)).ToList()))
            .SingleAsync();
}
