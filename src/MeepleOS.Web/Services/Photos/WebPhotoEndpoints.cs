using System.Net;
using System.Text;
using MeepleOS.BusinessLayer.Services;
using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Claims;
namespace MeepleOS.Web.Services;

internal static class WebPhotoEndpoints
{
    internal static void Map(WebApplication app)
    {
        app.MapGet("/expansions/cover/{expansionId:int}", async (int expansionId, HttpContext context,
            IDbContextFactory<MeepleDbContext> factory) =>
        {
            var accountId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            await using var db = await factory.CreateDbContextAsync();
            var accessible = await db.GameExpansions.AsNoTracking().AnyAsync(x => x.Id == expansionId &&
                (context.User.IsInRole("Admin") ||
                 db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.BoardGameId) ||
                 db.SessionPlayers.Any(p => p.Player.AccountId == accountId && p.GameSession.BoardGameId == x.BoardGameId)));
            if (!accessible) return Results.NotFound();
            var own = await db.AccountExpansionPhotos.AsNoTracking()
                .Where(x => x.AccountId == accountId && x.ExpansionId == expansionId)
                .Select(x => new { x.Photo, x.PhotoContentType, x.PhotoVersion }).SingleOrDefaultAsync();
            var fallback = own is null ? await db.GameExpansions.AsNoTracking().Where(x => x.Id == expansionId)
                .Select(x => new { x.Photo, x.PhotoContentType, x.PhotoVersion }).SingleOrDefaultAsync() : null;
            var bytes = own?.Photo ?? fallback?.Photo;
            var contentType = own?.PhotoContentType ?? fallback?.PhotoContentType;
            var version = own?.PhotoVersion ?? (fallback?.PhotoVersion is { } defaultVersion ? $"default-{defaultVersion}" : null);
            if (bytes is not { Length: > 0 } || contentType is null)
                return Results.NotFound();
            context.Response.Headers.CacheControl = "private, no-cache";
            if (version is not null)
            {
                var etag = $"\"{version}\"";
                context.Response.Headers.ETag = etag;
                if (context.Request.Headers.IfNoneMatch.ToString().Split(',')
                    .Any(value => string.Equals(value.Trim(), etag, StringComparison.Ordinal)))
                    return Results.StatusCode(StatusCodes.Status304NotModified);
            }
            return Results.File(bytes, contentType);
        }).RequireAuthorization();
        
        app.MapGet("/admin/expansion-photos/default/{expansionId:int}", async (int expansionId, HttpContext context,
            IDbContextFactory<MeepleDbContext> factory) =>
        {
            context.Response.Headers.CacheControl = "private, no-cache";
            await using var db = await factory.CreateDbContextAsync();
            var photo = await db.GameExpansions.AsNoTracking().Where(x => x.Id == expansionId)
                .Select(x => new { x.Photo, x.PhotoContentType }).SingleOrDefaultAsync();
            return photo?.Photo is { Length: > 0 } bytes && photo.PhotoContentType is not null
                ? Results.File(bytes, photo.PhotoContentType) : Results.NotFound();
        }).RequireAuthorization("Admin");
        
        app.MapGet("/games/cover/{boardGameId:int}", async (int boardGameId, HttpContext context,
            IDbContextFactory<MeepleDbContext> factory) =>
        {
            var accountId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (accountId is null) return Results.NotFound();
            await using var db = await factory.CreateDbContextAsync();
            var metadata = await db.AccountBoardgames.AsNoTracking()
                .Where(x => x.AccountId == accountId && x.BoardGameId == boardGameId)
                .Select(x => new { HasPhoto = x.Photo != null, x.PhotoContentType, x.PhotoVersion, x.PhotoMarginsChecked })
                .SingleOrDefaultAsync();
            if (metadata is null || !metadata.HasPhoto || metadata.PhotoContentType is null)
            {
                var fallback = await db.Boardgames.AsNoTracking()
                    .Where(x => x.Id == boardGameId && (x.IsPublishedInCatalog || context.User.IsInRole("Admin")
                        || db.AccountBoardgames.Any(a => a.AccountId == accountId && a.BoardGameId == x.Id)
                        || db.SessionPlayers.Any(p => p.Player.AccountId == accountId && p.GameSession.BoardGameId == x.Id)))
                    .Select(x => new { x.DefaultPhoto, x.DefaultPhotoContentType, x.DefaultPhotoVersion })
                    .SingleOrDefaultAsync();
                if (fallback?.DefaultPhoto is not { Length: > 0 } defaultBytes || fallback.DefaultPhotoContentType is null)
                    return Results.NotFound();
                context.Response.Headers.CacheControl = "private, no-cache";
                if (fallback.DefaultPhotoVersion is not null)
                {
                    var fallbackEtag = $"\"default-{fallback.DefaultPhotoVersion}\"";
                    context.Response.Headers.ETag = fallbackEtag;
                    if (context.Request.Headers.IfNoneMatch.ToString().Split(',')
                        .Any(value => string.Equals(value.Trim(), fallbackEtag, StringComparison.Ordinal)))
                        return Results.StatusCode(StatusCodes.Status304NotModified);
                }
                return Results.File(defaultBytes, fallback.DefaultPhotoContentType);
            }
            byte[]? normalizedBytes = null;
            string? normalizedContentType = null;
            var version = metadata.PhotoVersion;
            if (!metadata.PhotoMarginsChecked)
            {
                var existing = await db.AccountBoardgames.AsNoTracking()
                    .Where(x => x.AccountId == accountId && x.BoardGameId == boardGameId)
                    .Select(x => new { x.Photo, x.PhotoContentType, x.PhotoVersion }).SingleOrDefaultAsync();
                if (existing?.Photo is not { Length: > 0 } original || existing.PhotoContentType is null)
                    return Results.NotFound();
                var cropped = CoverDisplayImage.CropTransparentMargins(original, existing.PhotoContentType);
                if (cropped is { Length: > BoardgamePhotoService.MaxStoredBytes }) cropped = null;
                var nextVersion = cropped is null ? existing.PhotoVersion : Guid.NewGuid().ToString("N");
                var query = db.AccountBoardgames.Where(x => x.AccountId == accountId
                    && x.BoardGameId == boardGameId && !x.PhotoMarginsChecked && x.PhotoVersion == existing.PhotoVersion);
                var changed = cropped is null
                    ? await query.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.PhotoMarginsChecked, true))
                    : await query.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Photo, cropped)
                        .SetProperty(x => x.PhotoVersion, nextVersion)
                        .SetProperty(x => x.PhotoMarginsChecked, true));
                if (changed == 1)
                {
                    normalizedBytes = cropped ?? original;
                    normalizedContentType = existing.PhotoContentType;
                    version = nextVersion;
                }
                else
                {
                    version = await db.AccountBoardgames.AsNoTracking()
                        .Where(x => x.AccountId == accountId && x.BoardGameId == boardGameId)
                        .Select(x => x.PhotoVersion).SingleOrDefaultAsync();
                }
            }
            context.Response.Headers.CacheControl = "private, no-cache";
            if (version is not null)
            {
                var etag = $"\"{version}\"";
                context.Response.Headers.ETag = etag;
                if (context.Request.Headers.IfNoneMatch.ToString().Split(',')
                    .Any(value => string.Equals(value.Trim(), etag, StringComparison.Ordinal)))
                    return Results.StatusCode(StatusCodes.Status304NotModified);
            }
            if (normalizedBytes is not null)
                return Results.File(normalizedBytes, normalizedContentType);
            var photo = await db.AccountBoardgames.AsNoTracking()
                .Where(x => x.AccountId == accountId && x.BoardGameId == boardGameId)
                .Select(x => new { x.Photo, x.PhotoContentType, x.PhotoVersion }).SingleOrDefaultAsync();
            if (photo?.Photo is not { Length: > 0 } bytes || photo.PhotoContentType is null)
                return Results.NotFound();
            if (photo.PhotoVersion is not null)
                context.Response.Headers.ETag = $"\"{photo.PhotoVersion}\"";
            return Results.File(photo.Photo, photo.PhotoContentType);
        }).RequireAuthorization();
        app.MapGet("/players/photo/{playerId:int}", async (int playerId, HttpContext context,
            IDbContextFactory<MeepleDbContext> factory) =>
        {
            var accountId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (accountId is null) return Results.NotFound();
            await using var db = await factory.CreateDbContextAsync();
            var metadata = await db.AccountPlayers.AsNoTracking()
                .Where(x => x.AccountId == accountId && x.PlayerId == playerId)
                .Select(x => new { HasPhoto = x.Photo != null, x.PhotoContentType, x.PhotoVersion })
                .SingleOrDefaultAsync();
            if (metadata is null || !metadata.HasPhoto || metadata.PhotoContentType is null)
                return Results.NotFound();
            context.Response.Headers.CacheControl = "private, no-cache";
            if (metadata.PhotoVersion is not null)
            {
                var etag = $"\"{metadata.PhotoVersion}\"";
                context.Response.Headers.ETag = etag;
                if (context.Request.Headers.IfNoneMatch.ToString().Split(',')
                    .Any(value => string.Equals(value.Trim(), etag, StringComparison.Ordinal)))
                    return Results.StatusCode(StatusCodes.Status304NotModified);
            }
            var photo = await db.AccountPlayers.AsNoTracking()
                .Where(x => x.AccountId == accountId && x.PlayerId == playerId)
                .Select(x => new { x.Photo, x.PhotoContentType, x.PhotoVersion }).SingleOrDefaultAsync();
            if (photo?.Photo is not { Length: > 0 } bytes || photo.PhotoContentType is null)
                return Results.NotFound();
            if (photo.PhotoVersion is not null)
                context.Response.Headers.ETag = $"\"{photo.PhotoVersion}\"";
            return Results.File(bytes, photo.PhotoContentType);
        }).RequireAuthorization();
        app.MapGet("/expansions/photos/preview/{candidateId:long}", async (long candidateId, HttpContext context,
            IDbContextFactory<MeepleDbContext> factory) =>
        {
            var accountId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (accountId is null) return Results.NotFound();
            await using var db = await factory.CreateDbContextAsync();
            var image = await db.ExpansionPhotoCandidates.AsNoTracking()
                .Where(x => x.Id == candidateId && x.AccountId == accountId)
                .Select(x => new { x.Image, x.ContentType }).SingleOrDefaultAsync();
            if (image is null) return Results.NotFound();
            context.Response.Headers.CacheControl = "private, no-store";
            return Results.File(image.Image, image.ContentType);
        }).RequireAuthorization("Admin");
        
        app.MapGet("/games/photos/preview/{candidateId:long}", async (long candidateId, HttpContext context,
            IDbContextFactory<MeepleDbContext> factory) =>
        {
            var accountId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (accountId is null) return Results.NotFound();
            await using var db = await factory.CreateDbContextAsync();
            var image = await db.BoardgamePhotoCandidates.AsNoTracking()
                .Where(x => x.Id == candidateId && x.AccountId == accountId)
                .Select(x => new { x.Image, x.ContentType }).SingleOrDefaultAsync();
            if (image is null) return Results.NotFound();
            context.Response.Headers.CacheControl = "private, no-store";
            return Results.File(image.Image, image.ContentType);
        }).RequireAuthorization("Admin");
        app.MapGet("/admin/photos/default/{boardGameId:int}", async (int boardGameId,
            IDbContextFactory<MeepleDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var photo = await db.Boardgames.AsNoTracking().Where(x => x.Id == boardGameId)
                .Select(x => new { x.DefaultPhoto, x.DefaultPhotoContentType }).SingleOrDefaultAsync();
            return photo?.DefaultPhoto is { Length: > 0 } bytes && photo.DefaultPhotoContentType is not null
                ? Results.File(bytes, photo.DefaultPhotoContentType) : Results.NotFound();
        }).RequireAuthorization("Admin");
        app.MapGet("/admin/photos/source/{boardGameId:int}/{accountId}", async (int boardGameId,
            string accountId, IDbContextFactory<MeepleDbContext> factory) =>
        {
            await using var db = await factory.CreateDbContextAsync();
            var photo = await db.AccountBoardgames.AsNoTracking()
                .Where(x => x.BoardGameId == boardGameId && x.AccountId == accountId)
                .Select(x => new { x.Photo, x.PhotoContentType }).SingleOrDefaultAsync();
            return photo?.Photo is { Length: > 0 } bytes && photo.PhotoContentType is not null
                ? Results.File(bytes, photo.PhotoContentType) : Results.NotFound();
        }).RequireAuthorization("Admin");
    }
}
