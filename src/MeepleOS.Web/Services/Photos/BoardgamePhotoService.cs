using MeepleOS.BusinessLayer.Services;
using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.Web.Services;

public sealed class BoardgamePhotoService(IDbContextFactory<MeepleDbContext> dbFactory, IAccountContext account)
{
    public const int MaxStoredBytes = 2 * 1024 * 1024;
    public const long MaxUploadBytes = 25 * 1024 * 1024;

    public async Task<Dictionary<int, string>> GetAllAsync()
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var photos = await db.AccountBoardgames.AsNoTracking()
            .Where(x => x.AccountId == accountId && x.Photo != null && x.PhotoContentType != null)
            .Select(x => new { x.BoardGameId, x.Photo, x.PhotoContentType })
            .ToListAsync();
        return photos.ToDictionary(x => x.BoardGameId, x => ToDataUrl(x.Photo!, x.PhotoContentType!));
    }

    public async Task<HashSet<int>> GetAvailableGameIdsAsync()
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var ids = await db.AccountBoardgames.AsNoTracking()
            .Where(x => x.AccountId == accountId && x.Photo != null && x.PhotoContentType != null)
            .Select(x => x.BoardGameId).ToListAsync();
        return ids.ToHashSet();
    }

    public async Task<HashSet<int>> GetAvailableEffectiveGameIdsAsync()
    {
        var ids = await GetAvailableGameIdsAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        foreach (var id in await db.Boardgames.AsNoTracking()
            .Where(x => x.DefaultPhoto != null && x.DefaultPhotoContentType != null)
            .Select(x => x.Id).ToListAsync())
        {
            ids.Add(id);
        }

        return ids;
    }

    public async Task<string?> GetAsync(int boardGameId)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var photo = await db.AccountBoardgames.AsNoTracking()
            .Where(x => x.AccountId == accountId && x.BoardGameId == boardGameId)
            .Select(x => new { x.Photo, x.PhotoContentType }).SingleOrDefaultAsync();
        return photo?.Photo is { Length: > 0 } bytes && photo.PhotoContentType is { } contentType
            ? ToDataUrl(bytes, contentType) : null;
    }

    public async Task<bool> HasAsync(int boardGameId)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.AccountBoardgames.AsNoTracking().AnyAsync(x => x.AccountId == accountId
            && x.BoardGameId == boardGameId && x.Photo != null && x.PhotoContentType != null);
    }

    public async Task<bool> HasEffectiveAsync(int boardGameId)
    {
        if (await HasAsync(boardGameId))
        {
            return true;
        }

        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Boardgames.AsNoTracking().AnyAsync(x => x.Id == boardGameId
            && x.DefaultPhoto != null && x.DefaultPhotoContentType != null);
    }

    public async Task SetAsync(int boardGameId, byte[] bytes)
    {
        if (bytes.Length is 0 or > MaxStoredBytes)
        {
            throw new ArgumentException("De verwerkte afbeelding is te groot.");
        }

        var contentType = DetectContentType(bytes)
            ?? throw new ArgumentException("Kies een PNG-, JPEG- of WebP-afbeelding.");

        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var accountGame = await db.AccountBoardgames.SingleOrDefaultAsync(x =>
            x.AccountId == accountId && x.BoardGameId == boardGameId);
        if (accountGame is null)
        {
            var played = await db.SessionPlayers.AnyAsync(x => x.GameSession.BoardGameId == boardGameId
                && x.Player.AccountId == accountId);
            if (!played)
            {
                throw new InvalidOperationException("Bordspel niet gevonden in jouw account.");
            }

            accountGame = new AccountBoardgame
            {
                AccountId = accountId,
                BoardGameId = boardGameId,
                IsOwned = false
            };
            db.AccountBoardgames.Add(accountGame);
        }

        accountGame.Photo = NormalizePhoto(bytes, contentType);
        accountGame.PhotoContentType = contentType;
        accountGame.PhotoVersion = Guid.NewGuid().ToString("N");
        accountGame.PhotoMarginsChecked = true;
        var search = await db.BoardgamePhotoSearches.SingleOrDefaultAsync(x =>
            x.AccountId == accountId && x.BoardGameId == boardGameId);
        if (search is not null)
        {
            search.Status = "applied";
            search.CandidatesJson = null;
            search.Error = null;
        }
        await db.SaveChangesAsync();
        if (search is not null)
        {
            await db.BoardgamePhotoCandidates.Where(x => x.AccountId == accountId
                && x.BoardGameId == boardGameId).ExecuteDeleteAsync();
        }
    }

    public async Task SetWithoutBackgroundAsync(int boardGameId, byte[] pngBytes)
    {
        if (pngBytes.Length is 0 or > MaxStoredBytes || DetectContentType(pngBytes) != "image/png")
        {
            throw new ArgumentException("De bewerkte afbeelding moet een PNG van maximaal 2 MB zijn.");
        }

        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var row = await db.AccountBoardgames.SingleOrDefaultAsync(x => x.AccountId == accountId
            && x.BoardGameId == boardGameId && x.Photo != null && x.PhotoContentType != null)
            ?? throw new InvalidOperationException("Dit spel heeft geen afbeelding om te bewerken.");
        row.Photo = NormalizePhoto(pngBytes, "image/png");
        row.PhotoContentType = "image/png";
        row.PhotoVersion = Guid.NewGuid().ToString("N");
        row.PhotoMarginsChecked = true;
        await db.SaveChangesAsync();
    }

    public async Task SetIfMissingAsync(int boardGameId, byte[] bytes)
    {
        if (bytes.Length is 0 or > MaxStoredBytes || DetectContentType(bytes) is null)
        {
            throw new ArgumentException("Deze afbeelding kon niet worden opgeslagen.");
        }

        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var row = await db.AccountBoardgames.SingleOrDefaultAsync(x =>
            x.AccountId == accountId && x.BoardGameId == boardGameId);
        if (row is null)
        {
            var played = await db.SessionPlayers.AnyAsync(x => x.GameSession.BoardGameId == boardGameId
                && x.Player.AccountId == accountId);
            if (!played)
            {
                throw new InvalidOperationException("Bordspel niet gevonden in jouw account.");
            }

            row = new AccountBoardgame { AccountId = accountId, BoardGameId = boardGameId, IsOwned = false };
            db.AccountBoardgames.Add(row);
        }
        if (row.Photo is not null)
        {
            throw new InvalidOperationException("Dit spel heeft inmiddels een afbeelding.");
        }

        var contentType = DetectContentType(bytes)!;
        row.Photo = NormalizePhoto(bytes, contentType);
        row.PhotoContentType = contentType;
        row.PhotoVersion = Guid.NewGuid().ToString("N");
        row.PhotoMarginsChecked = true;
        await db.SaveChangesAsync();
    }

    public async Task RemoveAsync(int boardGameId)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var accountGame = await db.AccountBoardgames.SingleOrDefaultAsync(x =>
            x.AccountId == accountId && x.BoardGameId == boardGameId)
            ?? throw new InvalidOperationException("Bordspel niet gevonden in jouw account.");
        accountGame.Photo = null;
        accountGame.PhotoContentType = null;
        accountGame.PhotoVersion = null;
        accountGame.PhotoMarginsChecked = true;
        var search = await db.BoardgamePhotoSearches.SingleOrDefaultAsync(x =>
            x.AccountId == accountId && x.BoardGameId == boardGameId);
        if (search is not null)
        {
            search.Status = "removed";
            search.CandidatesJson = null;
            search.Error = null;
        }
        await db.SaveChangesAsync();
        if (search is not null)
        {
            await db.BoardgamePhotoCandidates.Where(x => x.AccountId == accountId
                && x.BoardGameId == boardGameId).ExecuteDeleteAsync();
        }
    }

    private static string ToDataUrl(byte[] bytes, string contentType) =>
        $"data:{contentType};base64,{Convert.ToBase64String(bytes)}";

    internal static byte[] NormalizePhoto(byte[] bytes, string contentType)
    {
        var cropped = CoverDisplayImage.CropTransparentMargins(bytes, contentType);
        return cropped is { Length: <= MaxStoredBytes } ? cropped : bytes;
    }

    internal static string? DetectContentType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 8 && bytes[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
        {
            return "image/png";
        }

        if (bytes.Length >= 3 && bytes[..3].SequenceEqual(new byte[] { 255, 216, 255 }))
        {
            return "image/jpeg";
        }

        if (bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8))
        {
            return "image/webp";
        }

        return null;
    }
}
