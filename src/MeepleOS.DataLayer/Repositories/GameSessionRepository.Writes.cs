using MeepleOS.BusinessLayer.Services;
using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.DataLayer.Repositories;

public sealed partial class GameSessionRepository
{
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
        if (session is null)
        {
            return null;
        }

        var requested = expansionIds.ToHashSet();
        if (await db.GameExpansions.CountAsync(x => x.BoardGameId == session.BoardGameId && requested.Contains(x.Id)) != requested.Count)
        {
            throw new ArgumentException("Een of meer uitbreidingen horen niet bij dit bordspel.", nameof(expansionIds));
        }

        db.GameSessionExpansions.RemoveRange(session.Expansions.Where(x => !requested.Contains(x.GameExpansionId)));
        var linked = session.Expansions.Select(x => x.GameExpansionId).ToHashSet();
        foreach (var expansionId in requested.Except(linked))
        {
            db.GameSessionExpansions.Add(new GameSessionExpansion { GameSessionId = id, GameExpansionId = expansionId });
        }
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
        {
            return null;
        }

        var playerIds = players.Select(x => x.PlayerId).ToArray();
        await ValidateUpdatedSessionAsync(db, accountId, boardGameId, playerIds, expansionIds);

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
        await UpdateSessionAccountLinksAsync(db, session, playerIds);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return await GetByIdAsync(db, id);
    }

    private static async Task ValidateUpdatedSessionAsync(MeepleDbContext db, string accountId,
        int boardGameId, int[] playerIds, IReadOnlyCollection<int> expansionIds)
    {
        if (!await db.AccountBoardgames.AnyAsync(x => x.AccountId == accountId && x.BoardGameId == boardGameId)
            && !await db.SessionPlayers.AnyAsync(x => x.Player.AccountId == accountId && x.GameSession.BoardGameId == boardGameId))
        {
            throw new ArgumentException("Het bordspel bestaat niet.", nameof(boardGameId));
        }

        if (await db.AccountPlayers.CountAsync(x => x.AccountId == accountId && playerIds.Contains(x.PlayerId)) != playerIds.Length)
        {
            throw new ArgumentException("Een of meer deelnemers bestaan niet.", "players");
        }

        var expansionIdArray = expansionIds.ToArray();
        if (await db.GameExpansions.CountAsync(x => x.BoardGameId == boardGameId && expansionIdArray.Contains(x.Id))
            != expansionIdArray.Length)
        {
            throw new ArgumentException("Een of meer uitbreidingen horen niet bij dit bordspel.", nameof(expansionIds));
        }
    }

    private static async Task UpdateSessionAccountLinksAsync(MeepleDbContext db, GameSession session, int[] playerIds)
    {
        var linkedAccountIds = (await db.Players.Where(x => playerIds.Contains(x.Id) && x.AccountId != null)
            .Select(x => x.AccountId!).Distinct().ToListAsync()).ToHashSet();
        if (session.CreatedByAccountId is { } creatorId)
        {
            linkedAccountIds.Add(creatorId);
        }

        var existingLinks = await db.AccountGameSessions.Where(x => x.GameSessionId == session.Id).ToListAsync();
        var existingAccountIds = existingLinks.Select(x => x.AccountId).ToHashSet();
        db.AccountGameSessions.RemoveRange(existingLinks.Where(x => !linkedAccountIds.Contains(x.AccountId)));
        foreach (var linkedId in linkedAccountIds.Where(x => !existingAccountIds.Contains(x)))
        {
            db.AccountGameSessions.Add(new AccountGameSession { AccountId = linkedId, GameSessionId = session.Id });
        }

        await LinkPlayersAsync(db, linkedAccountIds, playerIds);
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var session = await db.GameSessions.SingleOrDefaultAsync(x => x.Id == id && x.CreatedByAccountId == accountId);

        if (session is null)
        {
            return false;
        }

        db.GameSessions.Remove(session);
        await db.SaveChangesAsync();

        return true;
    }

}
