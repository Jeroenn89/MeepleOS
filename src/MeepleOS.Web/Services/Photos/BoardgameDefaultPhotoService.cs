using MeepleOS.BusinessLayer.Services;
using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.Web.Services;

public sealed record BoardgamePhotoState(bool HasOwnPhoto, bool HasDefaultPhoto);
public sealed record AdminGamePhotoItem(int Id, string Name, bool HasDefaultPhoto, int AccountPhotoCount);
public sealed record AdminGamePhotoPage(IReadOnlyList<AdminGamePhotoItem> Items, int TotalCount);
public sealed record AccountPhotoSource(string AccountId, string AccountName);
public sealed record AccountPhotoSuggestion(int BoardGameId, string AccountId, string AccountName);

public sealed class BoardgameDefaultPhotoService(IDbContextFactory<MeepleDbContext> factory, IAccountContext account)
{
    public async Task<BoardgamePhotoState> GetStateAsync(int boardGameId)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        var hasOwn = await db.AccountBoardgames.AnyAsync(x => x.AccountId == accountId
            && x.BoardGameId == boardGameId && x.Photo != null && x.PhotoContentType != null);
        var hasDefault = await db.Boardgames.AnyAsync(x => x.Id == boardGameId
            && x.DefaultPhoto != null && x.DefaultPhotoContentType != null);
        return new(hasOwn, hasDefault);
    }

    public async Task<List<AdminGamePhotoItem>> GetCatalogAsync()
    {
        await RequireAdminAsync();
        await using var db = await factory.CreateDbContextAsync();
        return await db.Boardgames.AsNoTracking().OrderBy(x => x.Name)
            .Select(x => new AdminGamePhotoItem(x.Id, x.Name,
                x.DefaultPhoto != null && x.DefaultPhotoContentType != null,
                db.AccountBoardgames.Count(a => a.BoardGameId == x.Id && a.Photo != null && a.PhotoContentType != null)))
            .ToListAsync();
    }

    public async Task<AdminGamePhotoPage> GetCatalogPageAsync(string? query, string filter, int page, int pageSize = 24)
    {
        await RequireAdminAsync();
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 60);
        await using var db = await factory.CreateDbContextAsync();
        var games = db.Boardgames.AsNoTracking().AsQueryable();
        var search = query?.Trim();
        if (!string.IsNullOrWhiteSpace(search))
        {
            games = games.Where(x => EF.Functions.Like(x.Name, $"%{search}%"));
        }

        games = filter switch
        {
            "missing" => games.Where(x => x.DefaultPhoto == null || x.DefaultPhotoContentType == null),
            "ready" => games.Where(x => x.DefaultPhoto != null && x.DefaultPhotoContentType != null),
            "sources" => games.Where(x => x.DefaultPhoto == null
                && db.AccountBoardgames.Any(a => a.BoardGameId == x.Id && a.Photo != null && a.PhotoContentType != null)),
            _ => games
        };
        var total = await games.CountAsync();
        var items = await games.OrderBy(x => x.Name).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new AdminGamePhotoItem(x.Id, x.Name,
                x.DefaultPhoto != null && x.DefaultPhotoContentType != null,
                db.AccountBoardgames.Count(a => a.BoardGameId == x.Id && a.Photo != null && a.PhotoContentType != null)))
            .ToListAsync();
        return new(items, total);
    }

    public async Task<HashSet<int>> GetDefaultPhotoIdsAsync()
    {
        await RequireAdminAsync();
        await using var db = await factory.CreateDbContextAsync();
        return (await db.Boardgames.AsNoTracking()
            .Where(x => x.DefaultPhoto != null && x.DefaultPhotoContentType != null)
            .Select(x => x.Id).ToListAsync()).ToHashSet();
    }

    public async Task<List<AccountPhotoSource>> GetSourcesAsync(int boardGameId)
    {
        await RequireAdminAsync();
        await using var db = await factory.CreateDbContextAsync();
        return await db.AccountBoardgames.AsNoTracking()
            .Where(x => x.BoardGameId == boardGameId && x.Photo != null && x.PhotoContentType != null)
            .OrderBy(x => x.Account.UserName)
            .Select(x => new AccountPhotoSource(x.AccountId, x.Account.UserName ?? x.AccountId))
            .ToListAsync();
    }

    public async Task<List<AccountPhotoSuggestion>> GetAllSourcesAsync()
    {
        await RequireAdminAsync();
        await using var db = await factory.CreateDbContextAsync();
        return await db.AccountBoardgames.AsNoTracking()
            .Where(x => x.Photo != null && x.PhotoContentType != null)
            .OrderBy(x => x.BoardGame.Name).ThenBy(x => x.Account.UserName)
            .Select(x => new AccountPhotoSuggestion(x.BoardGameId, x.AccountId, x.Account.UserName ?? x.AccountId))
            .ToListAsync();
    }

    public async Task SetAsync(int boardGameId, byte[] bytes)
    {
        await RequireAdminAsync();
        if (bytes.Length is 0 or > BoardgamePhotoService.MaxStoredBytes)
        {
            throw new ArgumentException("Kies een afbeelding van maximaal 2 MB.");
        }

        var type = BoardgamePhotoService.DetectContentType(bytes)
            ?? throw new ArgumentException("Kies een PNG-, JPEG- of WebP-afbeelding.");
        await using var db = await factory.CreateDbContextAsync();
        var game = await db.Boardgames.SingleOrDefaultAsync(x => x.Id == boardGameId)
            ?? throw new ArgumentException("Bordspel niet gevonden.");
        SetPhoto(game, bytes, type);
        await db.SaveChangesAsync();
    }

    public async Task SetWithoutBackgroundAsync(int boardGameId, byte[] pngBytes)
    {
        await RequireAdminAsync();
        if (pngBytes.Length is 0 or > BoardgamePhotoService.MaxStoredBytes
            || BoardgamePhotoService.DetectContentType(pngBytes) != "image/png")
        {
            throw new ArgumentException("De bewerkte afbeelding moet een PNG van maximaal 2 MB zijn.");
        }

        await using var db = await factory.CreateDbContextAsync();
        var game = await db.Boardgames.SingleOrDefaultAsync(x => x.Id == boardGameId
            && x.DefaultPhoto != null && x.DefaultPhotoContentType != null)
            ?? throw new ArgumentException("Dit spel heeft geen standaardafbeelding om te bewerken.");
        SetPhoto(game, pngBytes, "image/png");
        await db.SaveChangesAsync();
    }

    public async Task CopyFromAccountAsync(int boardGameId, string sourceAccountId)
    {
        await RequireAdminAsync();
        await using var db = await factory.CreateDbContextAsync();
        var source = await db.AccountBoardgames.AsNoTracking().SingleOrDefaultAsync(x =>
            x.AccountId == sourceAccountId && x.BoardGameId == boardGameId
            && x.Photo != null && x.PhotoContentType != null)
            ?? throw new ArgumentException("Deze accountfoto bestaat niet meer.");
        var game = await db.Boardgames.SingleOrDefaultAsync(x => x.Id == boardGameId)
            ?? throw new ArgumentException("Bordspel niet gevonden.");
        SetPhoto(game, source.Photo!, source.PhotoContentType!);
        await db.SaveChangesAsync();
    }

    public async Task RemoveAsync(int boardGameId)
    {
        await RequireAdminAsync();
        await using var db = await factory.CreateDbContextAsync();
        var game = await db.Boardgames.SingleOrDefaultAsync(x => x.Id == boardGameId)
            ?? throw new ArgumentException("Bordspel niet gevonden.");
        game.DefaultPhoto = null;
        game.DefaultPhotoContentType = null;
        game.DefaultPhotoVersion = null;
        await db.SaveChangesAsync();
    }

    public async Task RequireAdminAsync()
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        var allowed = await db.UserRoles.Join(db.Roles.Where(role => role.Name == "Admin"),
            assignment => assignment.RoleId, role => role.Id, (assignment, role) => assignment.UserId)
            .AnyAsync(id => id == accountId);
        if (!allowed)
        {
            throw new UnauthorizedAccessException("Alleen beheerders kunnen standaardafbeeldingen beheren.");
        }
    }

    private static void SetPhoto(MeepleOS.DataLayer.Data.Models.Boardgame game, byte[] bytes, string contentType)
    {
        var cropped = CoverDisplayImage.CropTransparentMargins(bytes, contentType);
        game.DefaultPhoto = cropped is { Length: <= BoardgamePhotoService.MaxStoredBytes } ? cropped : bytes;
        game.DefaultPhotoContentType = contentType;
        game.DefaultPhotoVersion = Guid.NewGuid().ToString("N");
    }
}
