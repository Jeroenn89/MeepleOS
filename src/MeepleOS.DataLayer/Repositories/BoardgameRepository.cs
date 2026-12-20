using MeepleOS.BusinessLayer.Repositories;
using MeepleOS.BusinessLayer.Services;
using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.DataLayer.Repositories;

public sealed class BoardgameRepository(IDbContextFactory<MeepleDbContext> dbFactory, IAccountContext account) : IBoardgameRepository
{
    public async Task<BoardgameResult> AddAsync(string name, int minPlayers, int? maxPlayers, int estimatedMinutes, bool lowestScoreWins)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var matches = await db.Boardgames.Where(x => EF.Functions.Collate(x.Name, "NOCASE") == name).ToListAsync();
        var game = matches.OrderBy(x => x.Id).FirstOrDefault(x => x.MinPlayers == minPlayers && x.MaxPlayers == maxPlayers
            && x.EstimatedMinutes == estimatedMinutes && x.LowestScoreWins == lowestScoreWins);
        if (game is null)
        {
            game = new Boardgame
            {
                Name = name,
                MinPlayers = minPlayers,
                MaxPlayers = maxPlayers,
                EstimatedMinutes = estimatedMinutes,
                LowestScoreWins = lowestScoreWins,
                CreatedByAccountId = accountId
            };
            db.Boardgames.Add(game);
        }
        var collection = await db.AccountBoardgames.FirstOrDefaultAsync(x => x.AccountId == accountId && x.BoardGameId == game.Id);
        if (collection is null)
        {
            db.AccountBoardgames.Add(new AccountBoardgame { AccountId = accountId, BoardGame = game });
        }
        else
        {
            collection.IsOwned = true;
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return new(game.Id, game.Name, game.MinPlayers, game.MaxPlayers, game.EstimatedMinutes, true, game.LowestScoreWins);
    }

    public async Task<List<BoardgameResult>> GetAllAsync()
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Boardgames
            .AsNoTracking()
            .Where(x => db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.Id)
                || db.SessionPlayers.Any(p => p.Player.AccountId == accountId && p.GameSession.BoardGameId == x.Id))
            .OrderBy(x => x.Name)
            .Select(x => new BoardgameResult(x.Id, x.Name, x.MinPlayers, x.MaxPlayers, x.EstimatedMinutes,
                db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.Id && a.IsOwned), x.LowestScoreWins, x.Description))
            .ToListAsync();
    }

    public async Task<List<BoardgameResult>> GetCollectionAsync()
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Boardgames.AsNoTracking()
            .Where(x => db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.Id && a.IsOwned))
            .OrderBy(x => x.Name)
            .Select(x => new BoardgameResult(x.Id, x.Name, x.MinPlayers, x.MaxPlayers, x.EstimatedMinutes, true, x.LowestScoreWins, x.Description))
            .ToListAsync();
    }

    public async Task<BoardgameResult?> FindInCatalogAsync(string name)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var matches = await db.Boardgames.AsNoTracking()
            .Where(x => EF.Functions.Collate(x.Name, "NOCASE") == name && x.IsPublishedInCatalog)
            .Select(x => new BoardgameResult(x.Id, x.Name, x.MinPlayers, x.MaxPlayers, x.EstimatedMinutes,
                db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.Id && a.IsOwned), x.LowestScoreWins, x.Description))
            .Take(2).ToListAsync();
        if (matches.Count > 1)
        {
            throw new InvalidOperationException($"Er staan meerdere bordspellen met de titel {name} in de catalogus.");
        }

        return matches.SingleOrDefault();
    }

    public async Task<BoardgameResult?> AddToCollectionAsync(int id)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var game = await db.Boardgames.SingleOrDefaultAsync(x => x.Id == id &&
            (x.IsPublishedInCatalog || db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.Id)
                || db.SessionPlayers.Any(p => p.Player.AccountId == accountId && p.GameSession.BoardGameId == x.Id)));
        if (game is null)
        {
            return null;
        }
        var collection = await db.AccountBoardgames.FirstOrDefaultAsync(x => x.AccountId == accountId && x.BoardGameId == id);
        if (collection is null)
        {
            db.AccountBoardgames.Add(new AccountBoardgame { AccountId = accountId, BoardGameId = id });
        }
        else
        {
            collection.IsOwned = true;
        }
        await db.SaveChangesAsync();
        return new(game.Id, game.Name, game.MinPlayers, game.MaxPlayers, game.EstimatedMinutes, true, game.LowestScoreWins);
    }

    public async Task<BoardgameResult?> RemoveFromCollectionAsync(int id)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var collection = await db.AccountBoardgames.Include(x => x.BoardGame)
            .SingleOrDefaultAsync(x => x.AccountId == accountId && x.BoardGameId == id);
        if (collection is null)
        {
            return null;
        }
        collection.IsOwned = false;
        await db.SaveChangesAsync();
        var game = collection.BoardGame;
        return new(game.Id, game.Name, game.MinPlayers, game.MaxPlayers, game.EstimatedMinutes, false, game.LowestScoreWins);
    }

    public async Task<BoardgameResult?> GetByIdAsync(int id)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Boardgames
            .AsNoTracking()
            .Where(x => x.Id == id && (db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.Id)
                || db.SessionPlayers.Any(p => p.Player.AccountId == accountId && p.GameSession.BoardGameId == x.Id)))
            .Select(x => new BoardgameResult(x.Id, x.Name, x.MinPlayers, x.MaxPlayers, x.EstimatedMinutes,
                db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.Id && a.IsOwned), x.LowestScoreWins, x.Description))
            .SingleOrDefaultAsync();
    }

    public async Task<BoardgameResult?> UpdateAsync(int id, string name, int minPlayers, int? maxPlayers, int estimatedMinutes, bool lowestScoreWins)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var game = await db.Boardgames.SingleOrDefaultAsync(x => x.Id == id &&
            db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.Id));
        if (game is null)
        {
            return null;
        }
        // De scoreregel hoort bij het gedeelde catalogusspel en mag voor alle accounts worden gecorrigeerd.
        // Andere spelgegevens blijven beschermd wanneer het spel in meerdere collecties staat.
        if ((game.IsPublishedInCatalog || await db.AccountBoardgames.AnyAsync(x => x.BoardGameId == id && x.AccountId != accountId))
            && (game.Name != name || game.MinPlayers != minPlayers || game.MaxPlayers != maxPlayers
                || game.EstimatedMinutes != estimatedMinutes || game.LowestScoreWins != lowestScoreWins))
        {
            throw new InvalidOperationException("Dit bordspel is gedeeld en kan niet rechtstreeks worden gewijzigd.");
        }

        game.Name = name;
        game.MinPlayers = minPlayers;
        game.MaxPlayers = maxPlayers;
        game.EstimatedMinutes = estimatedMinutes;
        game.LowestScoreWins = lowestScoreWins;
        await db.SaveChangesAsync();

        return new(game.Id, game.Name, game.MinPlayers, game.MaxPlayers, game.EstimatedMinutes, true, game.LowestScoreWins);
    }

    public async Task<bool> HasSessionsAsync(int id)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!await db.AccountBoardgames.AnyAsync(x => x.AccountId == accountId && x.BoardGameId == id))
        {
            return false;
        }

        return await db.GameSessions.AnyAsync(x => x.BoardGameId == id);
    }

    public async Task<bool> HasExpansionsAsync(int id)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!await db.AccountBoardgames.AnyAsync(x => x.AccountId == accountId && x.BoardGameId == id))
        {
            return false;
        }

        return await db.GameExpansions.AnyAsync(x => x.BoardGameId == id);
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var game = await db.Boardgames.SingleOrDefaultAsync(x => x.Id == id &&
            db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.Id));
        if (game is null)
        {
            return false;
        }

        var collection = await db.AccountBoardgames.SingleAsync(x => x.AccountId == accountId && x.BoardGameId == id);
        db.AccountBoardgames.Remove(collection);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex)
        {
            throw new InvalidOperationException("Dit bordspel kan niet worden verwijderd: er zijn gespeelde potjes of uitbreidingen aan gekoppeld.", ex);
        }

        return true;
    }
}
