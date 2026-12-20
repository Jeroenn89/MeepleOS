using MeepleOS.BusinessLayer.Services;
using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.Web.Services;

public sealed record CatalogGame(int Id, string Name, int MinPlayers, int? MaxPlayers, int EstimatedMinutes,
    string? Description, bool IsPublished, bool IsOwned, int CollectionCount, bool HasPhoto, bool LowestScoreWins,
    string? OriginAccountId, string OriginName);
public sealed record CatalogPage(IReadOnlyList<CatalogGame> Items, int TotalCount);
public sealed record CatalogOrigin(string AccountId, string Name, int GameCount);

public sealed class BoardgameCatalogService(IDbContextFactory<MeepleDbContext> factory, IAccountContext account)
{
    public Task<CatalogPage> GetPublishedAsync(string? search, int? players, int? maxMinutes, int page = 1, int pageSize = 24,
        string collectionFilter = "all")
        => GetPageAsync(false, search, "published", players, maxMinutes, page, pageSize, collectionFilter, null, null);

    public Task<CatalogPage> GetAdminAsync(string? search, string filter, int page = 1, int pageSize = 24,
        string? originSearch = null, string? originAccountId = null)
        => GetPageAsync(true, search, filter, null, null, page, pageSize, "all", originSearch, originAccountId);

    private async Task<CatalogPage> GetPageAsync(bool admin, string? search, string filter,
        int? players, int? maxMinutes, int page, int pageSize, string collectionFilter,
        string? originSearch, string? originAccountId)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        if (admin)
        {
            await RequireAdminAsync(db, accountId);
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        IQueryable<Boardgame> query = db.Boardgames.AsNoTracking();
        query = filter switch
        {
            "published" => query.Where(x => x.IsPublishedInCatalog),
            "unpublished" when admin => query.Where(x => !x.IsPublishedInCatalog),
            "all" when admin => query,
            _ => query.Where(x => x.IsPublishedInCatalog)
        };
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => EF.Functions.Like(x.Name, "%" + term + "%"));
        }
        if (players is > 0)
        {
            query = query.Where(x => x.MinPlayers <= players && (x.MaxPlayers == null || x.MaxPlayers >= players));
        }

        if (maxMinutes is > 0)
        {
            query = query.Where(x => x.EstimatedMinutes <= maxMinutes);
        }

        if (!admin)
        {
            if (collectionFilter == "owned")
            {
                query = query.Where(x => db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.Id && a.IsOwned));
            }
            else if (collectionFilter == "missing")
            {
                query = query.Where(x => !db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.Id && a.IsOwned));
            }
        }
        else if (originAccountId is not null)
        {
            query = originAccountId.Length == 0
                ? query.Where(x => x.CreatedByAccountId == null)
                : query.Where(x => x.CreatedByAccountId == originAccountId);
        }
        else if (!string.IsNullOrWhiteSpace(originSearch))
        {
            var originTerm = originSearch.Trim();
            var includeUnknown = "Onbekend".Contains(originTerm, StringComparison.OrdinalIgnoreCase);
            query = query.Where(x => (includeUnknown && x.CreatedByAccountId == null)
                || db.Users.Any(u => u.Id == x.CreatedByAccountId && u.UserName != null
                    && EF.Functions.Like(u.UserName, "%" + originTerm + "%")));
        }
        var total = await query.CountAsync();
        var items = await query.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new CatalogGame(x.Id, x.Name, x.MinPlayers, x.MaxPlayers, x.EstimatedMinutes,
                x.Description, x.IsPublishedInCatalog,
                db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.Id && a.IsOwned),
                admin ? db.AccountBoardgames.Count(a => a.BoardGameId == x.Id && a.IsOwned) : 0,
                x.DefaultPhoto != null && x.DefaultPhotoContentType != null, x.LowestScoreWins,
                admin ? x.CreatedByAccountId : null,
                admin ? x.CreatedByAccountId == null ? "Onbekend"
                    : db.Users.Where(u => u.Id == x.CreatedByAccountId).Select(u => u.UserName).FirstOrDefault() ?? "Verwijderd account"
                    : ""))
            .ToListAsync();
        return new(items, total);
    }

    public async Task<List<CatalogOrigin>> FindOriginsAsync(string search)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        await RequireAdminAsync(db, accountId);
        search = search.Trim();
        if (search.Length == 0)
        {
            return [];
        }

        var results = await db.Users.AsNoTracking()
            .Where(u => u.UserName != null && EF.Functions.Like(u.UserName, "%" + search + "%")
                && db.Boardgames.Any(g => g.CreatedByAccountId == u.Id))
            .OrderBy(u => u.UserName).Take(8)
            .Select(u => new CatalogOrigin(u.Id, u.UserName!, db.Boardgames.Count(g => g.CreatedByAccountId == u.Id)))
            .ToListAsync();
        if ("Onbekend".Contains(search, StringComparison.OrdinalIgnoreCase)
            && await db.Boardgames.AnyAsync(g => g.CreatedByAccountId == null))
        {
            results.Insert(0, new CatalogOrigin("", "Onbekend", await db.Boardgames.CountAsync(g => g.CreatedByAccountId == null)));
        }

        return results;
    }

    public async Task<bool> AddToCollectionAsync(int gameId)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        if (!await db.Boardgames.AnyAsync(x => x.Id == gameId && x.IsPublishedInCatalog))
        {
            throw new ArgumentException("Dit spel staat niet in de spelcatalogus.");
        }

        var link = await db.AccountBoardgames.SingleOrDefaultAsync(x => x.AccountId == accountId && x.BoardGameId == gameId);
        if (link?.IsOwned == true)
        {
            return false;
        }

        if (link is null)
        {
            db.AccountBoardgames.Add(new AccountBoardgame { AccountId = accountId, BoardGameId = gameId });
        }
        else
        {
            link.IsOwned = true;
        }

        await db.SaveChangesAsync();
        return true;
    }

    public async Task SetPublishedAsync(int gameId, bool published)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        await RequireAdminAsync(db, accountId);
        var game = await db.Boardgames.SingleOrDefaultAsync(x => x.Id == gameId)
            ?? throw new ArgumentException("Bordspel niet gevonden.");
        game.IsPublishedInCatalog = published;
        await db.SaveChangesAsync();
    }

    public async Task UpdateAsync(int gameId, string name, int minPlayers, int? maxPlayers,
        int minutes, string? description, bool lowestScoreWins)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        await RequireAdminAsync(db, accountId);
        name = name.Trim();
        description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (name.Length is < 1 or > 200 || minPlayers < 1 || maxPlayers < minPlayers || minutes < 1 || description?.Length > 4000)
        {
            throw new ArgumentException("Controleer naam, spelersaantal, speelduur en beschrijving.");
        }

        var game = await db.Boardgames.SingleOrDefaultAsync(x => x.Id == gameId)
            ?? throw new ArgumentException("Bordspel niet gevonden.");
        game.Name = name;
        game.MinPlayers = minPlayers;
        game.MaxPlayers = maxPlayers;
        game.EstimatedMinutes = minutes;
        game.Description = description;
        game.LowestScoreWins = lowestScoreWins;
        await db.SaveChangesAsync();
    }

    private static async Task RequireAdminAsync(MeepleDbContext db, string accountId)
    {
        var allowed = await db.UserRoles.Join(db.Roles.Where(x => x.Name == "Admin"),
            membership => membership.RoleId, role => role.Id, (membership, role) => membership.UserId)
            .AnyAsync(id => id == accountId);
        if (!allowed)
        {
            throw new UnauthorizedAccessException("Alleen beheerders kunnen de spelcatalogus beheren.");
        }
    }
}
