using MeepleOS.DataLayer.Data.Context;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace MeepleOS.Web.Services;

internal static partial class WebPhotoEndpoints
{
    private static void MapPreviewsAndSources(WebApplication app)
    {
        app.MapGet("/expansions/photos/preview/{candidateId:long}", async (long candidateId, HttpContext context,
            IDbContextFactory<MeepleDbContext> factory) =>
        {
            var accountId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (accountId is null)
            {
                return Results.NotFound();
            }

            await using var db = await factory.CreateDbContextAsync();
            var image = await db.ExpansionPhotoCandidates.AsNoTracking()
                .Where(x => x.Id == candidateId && x.AccountId == accountId)
                .Select(x => new { x.Image, x.ContentType }).SingleOrDefaultAsync();
            if (image is null)
            {
                return Results.NotFound();
            }

            context.Response.Headers.CacheControl = "private, no-store";
            return Results.File(image.Image, image.ContentType);
        }).RequireAuthorization("Admin");

        app.MapGet("/games/photos/preview/{candidateId:long}", async (long candidateId, HttpContext context,
            IDbContextFactory<MeepleDbContext> factory) =>
        {
            var accountId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (accountId is null)
            {
                return Results.NotFound();
            }

            await using var db = await factory.CreateDbContextAsync();
            var image = await db.BoardgamePhotoCandidates.AsNoTracking()
                .Where(x => x.Id == candidateId && x.AccountId == accountId)
                .Select(x => new { x.Image, x.ContentType }).SingleOrDefaultAsync();
            if (image is null)
            {
                return Results.NotFound();
            }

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
