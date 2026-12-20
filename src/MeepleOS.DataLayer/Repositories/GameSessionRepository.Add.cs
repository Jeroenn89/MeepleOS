using MeepleOS.BusinessLayer.Services;
using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.DataLayer.Repositories;

public sealed partial class GameSessionRepository
{
    public async Task<GameSessionResult> AddAsync(int boardGameId, DateOnly playedAt, string? notes,
        IReadOnlyList<SessionPlayerInput> players, IReadOnlySet<int> winnerPlayerIds,
        IReadOnlyCollection<int> expansionIds)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!await db.AccountBoardgames.AnyAsync(x => x.AccountId == accountId && x.BoardGameId == boardGameId)
            && !await db.SessionPlayers.AnyAsync(x => x.Player.AccountId == accountId && x.GameSession.BoardGameId == boardGameId))
        {
            throw new UnauthorizedAccessException("Het bordspel is niet beschikbaar.");
        }

        var playerIds = players.Select(x => x.PlayerId).ToArray();
        if (await db.AccountPlayers.CountAsync(x => x.AccountId == accountId && playerIds.Contains(x.PlayerId)) != playerIds.Length)
        {
            throw new UnauthorizedAccessException("Een of meer spelers zijn niet beschikbaar.");
        }

        var expansionIdArray = expansionIds.ToArray();
        if (await db.GameExpansions.CountAsync(x => x.BoardGameId == boardGameId && expansionIdArray.Contains(x.Id))
            != expansionIdArray.Length)
        {
            throw new ArgumentException("Een of meer uitbreidingen horen niet bij dit bordspel.", nameof(expansionIds));
        }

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
        var otherAccounts = linkedAccounts.Where(x => x != accountId).ToArray();
        foreach (var linkedId in otherAccounts)
        {
            db.AccountGameSessions.Add(new AccountGameSession { AccountId = linkedId, GameSession = session });
        }

        await LinkPlayersAsync(db, otherAccounts, playerIds);
        await db.SaveChangesAsync();

        return await GetByIdAsync(db, session.Id);
    }

}
