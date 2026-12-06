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

    public async Task SetAsync(int boardGameId, byte[] bytes)
    {
        if (bytes.Length is 0 or > MaxStoredBytes)
            throw new ArgumentException("De verwerkte afbeelding is te groot.");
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
                throw new InvalidOperationException("Bordspel niet gevonden in jouw account.");
            accountGame = new AccountBoardgame
            {
                AccountId = accountId, BoardGameId = boardGameId, IsOwned = false
            };
            db.AccountBoardgames.Add(accountGame);
        }

        accountGame.Photo = bytes;
        accountGame.PhotoContentType = contentType;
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
