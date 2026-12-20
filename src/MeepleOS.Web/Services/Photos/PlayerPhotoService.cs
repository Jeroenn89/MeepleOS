using MeepleOS.BusinessLayer.Services;
using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.Web.Services;

public sealed class PlayerPhotoService(IDbContextFactory<MeepleDbContext> dbFactory, IAccountContext account)
{
    public const int MaxPhotoBytes = 2 * 1024 * 1024;

    public async Task<HashSet<int>> GetAvailablePlayerIdsAsync()
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        return (await db.AccountPlayers.AsNoTracking()
            .Where(x => x.AccountId == accountId && x.Photo != null && x.PhotoContentType != null)
            .Select(x => x.PlayerId).ToListAsync()).ToHashSet();
    }

    public async Task<Dictionary<int, string>> GetAllAsync()
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var photos = await db.AccountPlayers.AsNoTracking()
            .Where(x => x.AccountId == accountId && x.Photo != null && x.PhotoContentType != null)
            .Select(x => new { x.PlayerId, x.Photo, x.PhotoContentType }).ToListAsync();
        return photos.ToDictionary(x => x.PlayerId, x => ToDataUrl(x.Photo!, x.PhotoContentType!));
    }

    public async Task<string?> GetAsync(int playerId)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var photo = await db.AccountPlayers.AsNoTracking()
            .Where(x => x.AccountId == accountId && x.PlayerId == playerId)
            .Select(x => new { x.Photo, x.PhotoContentType }).SingleOrDefaultAsync();
        return photo?.Photo is { Length: > 0 } bytes && photo.PhotoContentType is { } contentType
            ? ToDataUrl(bytes, contentType) : null;
    }

    public async Task SetAsync(int playerId, byte[] bytes)
    {
        if (bytes.Length is 0 or > MaxPhotoBytes)
            throw new ArgumentException("Kies een afbeelding van maximaal 2 MB.");
        var contentType = DetectContentType(bytes)
            ?? throw new ArgumentException("Kies een PNG-, JPEG- of WebP-afbeelding.");

        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var accountPlayer = await db.AccountPlayers.SingleOrDefaultAsync(x =>
            x.AccountId == accountId && x.PlayerId == playerId)
            ?? throw new InvalidOperationException("Speler niet gevonden in jouw account.");
        accountPlayer.Photo = bytes;
        accountPlayer.PhotoContentType = contentType;
        accountPlayer.PhotoVersion = Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync();
    }

    public async Task RemoveAsync(int playerId)
    {
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var accountPlayer = await db.AccountPlayers.SingleOrDefaultAsync(x =>
            x.AccountId == accountId && x.PlayerId == playerId)
            ?? throw new InvalidOperationException("Speler niet gevonden in jouw account.");
        accountPlayer.Photo = null;
        accountPlayer.PhotoContentType = null;
        accountPlayer.PhotoVersion = null;
        await db.SaveChangesAsync();
    }

    private static string ToDataUrl(byte[] bytes, string contentType) =>
        $"data:{contentType};base64,{Convert.ToBase64String(bytes)}";

    private static string? DetectContentType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 8 && bytes[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            return "image/png";
        if (bytes.Length >= 3 && bytes[..3].SequenceEqual(new byte[] { 255, 216, 255 }))
            return "image/jpeg";
        if (bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8))
            return "image/webp";
        return null;
    }
}
