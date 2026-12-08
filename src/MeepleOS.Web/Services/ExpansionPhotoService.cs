using MeepleOS.BusinessLayer.Services;
using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.Web.Services;

public sealed record AdminExpansionPhotoItem(int Id, string Name, string BoardGameName, bool HasPhoto);
public sealed record AdminExpansionPhotoPage(IReadOnlyList<AdminExpansionPhotoItem> Items, int TotalCount);
public sealed record ExpansionPhotoState(bool HasOwnPhoto, bool HasDefaultPhoto);

public sealed class ExpansionPhotoService(IDbContextFactory<MeepleDbContext> factory,
    IAccountContext account, BoardgameDefaultPhotoService adminPhotos)
{
    public async Task<AdminExpansionPhotoPage> GetCatalogPageAsync(string? search, string filter, int page, int pageSize = 24)
    {
        await adminPhotos.RequireAdminAsync();
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 60);
        await using var db = await factory.CreateDbContextAsync();
        var query = db.GameExpansions.AsNoTracking().AsQueryable();
        var term = search?.Trim();
        if (!string.IsNullOrWhiteSpace(term))
            query = query.Where(x => EF.Functions.Like(x.Name, $"%{term}%") ||
                EF.Functions.Like(x.BoardGame.Name, $"%{term}%"));
        query = filter switch
        {
            "missing" => query.Where(x => x.Photo == null || x.PhotoContentType == null),
            "ready" => query.Where(x => x.Photo != null && x.PhotoContentType != null),
            _ => query
        };
        var total = await query.CountAsync();
        var items = await query.OrderBy(x => x.BoardGame.Name).ThenBy(x => x.Name).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new AdminExpansionPhotoItem(x.Id, x.Name, x.BoardGame.Name,
                x.Photo != null && x.PhotoContentType != null)).ToListAsync();
        return new(items, total);
    }

    public async Task<HashSet<int>> GetAvailableIdsAsync()
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        var ids = (await db.GameExpansions.AsNoTracking().Where(x => x.Photo != null && x.PhotoContentType != null &&
            (db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.BoardGameId) ||
             db.SessionPlayers.Any(p => p.Player.AccountId == accountId && p.GameSession.BoardGameId == x.BoardGameId)))
            .Select(x => x.Id).ToListAsync()).ToHashSet();
        foreach (var id in await db.AccountExpansionPhotos.AsNoTracking()
            .Where(x => x.AccountId == accountId).Select(x => x.ExpansionId).ToListAsync()) ids.Add(id);
        return ids;
    }

    public async Task<ExpansionPhotoState> GetStateAsync(int expansionId)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        var hasOwn = await db.AccountExpansionPhotos.AsNoTracking().AnyAsync(x =>
            x.AccountId == accountId && x.ExpansionId == expansionId);
        var hasDefault = await db.GameExpansions.AsNoTracking().AnyAsync(x => x.Id == expansionId
            && x.Photo != null && x.PhotoContentType != null);
        return new(hasOwn, hasDefault);
    }

    public async Task SetOwnAsync(int expansionId, byte[] bytes)
    {
        var type = ValidatePhoto(bytes);
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        if (!await db.GameExpansions.AnyAsync(x => x.Id == expansionId &&
            (db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.BoardGameId) ||
             db.SessionPlayers.Any(p => p.Player.AccountId == accountId && p.GameSession.BoardGameId == x.BoardGameId))))
            throw new InvalidOperationException("Deze uitbreiding is niet beschikbaar voor jouw account.");
        var row = await db.AccountExpansionPhotos.SingleOrDefaultAsync(x =>
            x.AccountId == accountId && x.ExpansionId == expansionId);
        if (row is null)
        {
            row = new AccountExpansionPhoto
            {
                AccountId = accountId, ExpansionId = expansionId,
                Photo = [], PhotoContentType = type, PhotoVersion = ""
            };
            db.AccountExpansionPhotos.Add(row);
        }
        row.Photo = NormalizePhoto(bytes, type);
        row.PhotoContentType = type;
        row.PhotoVersion = Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync();
    }

    public async Task RemoveOwnAsync(int expansionId)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        var row = await db.AccountExpansionPhotos.SingleOrDefaultAsync(x =>
            x.AccountId == accountId && x.ExpansionId == expansionId)
            ?? throw new InvalidOperationException("Deze uitbreiding heeft geen eigen afbeelding.");
        db.AccountExpansionPhotos.Remove(row);
        await db.SaveChangesAsync();
    }

    public async Task SetOwnWithoutBackgroundAsync(int expansionId, byte[] pngBytes)
    {
        ValidateTransparentPhoto(pngBytes);
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        var row = await db.AccountExpansionPhotos.SingleOrDefaultAsync(x =>
            x.AccountId == accountId && x.ExpansionId == expansionId)
            ?? throw new InvalidOperationException("Deze uitbreiding heeft geen eigen afbeelding om te bewerken.");
        row.Photo = NormalizePhoto(pngBytes, "image/png");
        row.PhotoContentType = "image/png";
        row.PhotoVersion = Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync();
    }

    public async Task SetDefaultAsync(int expansionId, byte[] bytes)
    {
        await adminPhotos.RequireAdminAsync();
        var type = ValidatePhoto(bytes);
        await using var db = await factory.CreateDbContextAsync();
        var expansion = await db.GameExpansions.SingleOrDefaultAsync(x => x.Id == expansionId)
            ?? throw new ArgumentException("Uitbreiding niet gevonden.");
        expansion.Photo = NormalizePhoto(bytes, type);
        expansion.PhotoContentType = type;
        expansion.PhotoVersion = Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync();
    }

    public async Task RemoveDefaultAsync(int expansionId)
    {
        await adminPhotos.RequireAdminAsync();
        await using var db = await factory.CreateDbContextAsync();
        var expansion = await db.GameExpansions.SingleOrDefaultAsync(x => x.Id == expansionId)
            ?? throw new ArgumentException("Uitbreiding niet gevonden.");
        expansion.Photo = null;
        expansion.PhotoContentType = null;
        expansion.PhotoVersion = null;
        await db.SaveChangesAsync();
    }

    public async Task SetDefaultWithoutBackgroundAsync(int expansionId, byte[] pngBytes)
    {
        await adminPhotos.RequireAdminAsync();
        ValidateTransparentPhoto(pngBytes);
        await using var db = await factory.CreateDbContextAsync();
        var expansion = await db.GameExpansions.SingleOrDefaultAsync(x => x.Id == expansionId &&
            x.Photo != null && x.PhotoContentType != null)
            ?? throw new InvalidOperationException("Deze uitbreiding heeft geen afbeelding om te bewerken.");
        expansion.Photo = NormalizePhoto(pngBytes, "image/png");
        expansion.PhotoContentType = "image/png";
        expansion.PhotoVersion = Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync();
    }

    private static string ValidatePhoto(byte[] bytes)
    {
        if (bytes.Length is 0 or > BoardgamePhotoService.MaxStoredBytes)
            throw new ArgumentException("Kies een afbeelding van maximaal 2 MB.");
        return BoardgamePhotoService.DetectContentType(bytes)
            ?? throw new ArgumentException("Kies een PNG-, JPEG- of WebP-afbeelding.");
    }

    private static void ValidateTransparentPhoto(byte[] bytes)
    {
        if (bytes.Length is 0 or > BoardgamePhotoService.MaxStoredBytes ||
            BoardgamePhotoService.DetectContentType(bytes) != "image/png")
            throw new ArgumentException("De bewerkte afbeelding moet een PNG van maximaal 2 MB zijn.");
    }

    private static byte[] NormalizePhoto(byte[] bytes, string contentType)
    {
        var cropped = CoverDisplayImage.CropTransparentMargins(bytes, contentType);
        return cropped is { Length: <= BoardgamePhotoService.MaxStoredBytes } ? cropped : bytes;
    }
}
