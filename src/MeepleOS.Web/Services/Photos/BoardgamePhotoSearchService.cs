using MeepleOS.BusinessLayer.Services;
using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.Web.Services;

public sealed record PhotoCandidate(string ImageUrl, string SourceUrl, string? Description = null);
public sealed record SavedPhotoCandidate(long Id, string SourceUrl);
public sealed record PhotoSearchItem(int TargetId, string Name, string Status,
    IReadOnlyList<SavedPhotoCandidate> Candidates, string? Error);

public sealed class BoardgamePhotoSearchService(
    IDbContextFactory<MeepleDbContext> dbFactory, IAccountContext account,
    BoardgameDefaultPhotoService defaults,
    ILogger<BoardgamePhotoSearchService> logger)
{
    public async Task<int> QueueMissingAsync()
    {
        await defaults.RequireAdminAsync();
        var accountId = await account.GetAccountIdAsync();
        var available = await defaults.GetCatalogAsync();
        var existingPhotos = await defaults.GetDefaultPhotoIdsAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var existing = (await db.BoardgamePhotoSearches.Where(x => x.AccountId == accountId)
            .ToListAsync()).ToDictionary(x => x.BoardGameId);
        var queued = 0;
        foreach (var game in available.Where(x => !existingPhotos.Contains(x.Id)))
        {
            if (!existing.TryGetValue(game.Id, out var row))
            {
                db.BoardgamePhotoSearches.Add(new BoardgamePhotoSearch
                {
                    AccountId = accountId,
                    BoardGameId = game.Id
                });
                queued++;
            }
            else if (row.Status is "applied" or "removed")
            {
                row.Status = "pending";
                row.LastAttemptUtc = null;
                row.Error = null;
                row.CandidatesJson = null;
                queued++;
            }
        }
        await db.SaveChangesAsync();
        return queued;
    }

    public async Task<List<PhotoSearchItem>> GetItemsAsync()
    {
        await defaults.RequireAdminAsync();
        var accountId = await account.GetAccountIdAsync();
        var available = await defaults.GetCatalogAsync();
        var photoIds = await defaults.GetDefaultPhotoIdsAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var rows = await db.BoardgamePhotoSearches.AsNoTracking()
            .Where(x => x.AccountId == accountId)
            .OrderBy(x => x.BoardGame.Name)
            .Select(x => new { x.BoardGameId, x.BoardGame.Name, x.Status, x.CandidatesJson, x.Error })
            .ToListAsync();
        var saved = await db.BoardgamePhotoCandidates.AsNoTracking()
            .Where(x => x.AccountId == accountId)
            .Select(x => new { x.BoardGameId, x.Id, x.SourceUrl }).ToListAsync();
        var byGame = saved.GroupBy(x => x.BoardGameId).ToDictionary(x => x.Key,
            x => (IReadOnlyList<SavedPhotoCandidate>)x.Select(c => new SavedPhotoCandidate(c.Id, c.SourceUrl)).ToList());
        var byRow = rows.ToDictionary(x => x.BoardGameId);
        return available.Select(game =>
        {
            if (photoIds.Contains(game.Id))
            {
                return new PhotoSearchItem(game.Id, game.Name, "with-photo", [], null);
            }

            if (!byRow.TryGetValue(game.Id, out var row))
            {
                return new PhotoSearchItem(game.Id, game.Name, "not-queued", [], null);
            }

            var status = row.Status switch
            {
                "applied" or "removed" => "not-queued",
                "suggested" when !byGame.ContainsKey(game.Id) => "pending",
                _ => row.Status
            };
            return new PhotoSearchItem(game.Id, game.Name, status,
                byGame.GetValueOrDefault(game.Id) ?? [], row.Error);
        }).ToList();
    }

    public async Task ApplyAsync(int boardGameId, long candidateId)
    {
        await defaults.RequireAdminAsync();
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var row = await db.BoardgamePhotoSearches.SingleOrDefaultAsync(x =>
            x.AccountId == accountId && x.BoardGameId == boardGameId && x.Status == "suggested")
            ?? throw new InvalidOperationException("Dit voorstel is niet beschikbaar.");
        var candidate = await db.BoardgamePhotoCandidates.SingleOrDefaultAsync(x =>
            x.Id == candidateId && x.AccountId == accountId && x.BoardGameId == boardGameId)
            ?? throw new InvalidOperationException("Deze afbeelding hoort niet bij het voorstel.");
        if ((await defaults.GetDefaultPhotoIdsAsync()).Contains(boardGameId))
        {
            throw new InvalidOperationException("Dit spel heeft inmiddels een afbeelding.");
        }

        try
        {
            await defaults.SetAsync(boardGameId, candidate.Image);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Voorgestelde bordspelafbeelding opslaan mislukt voor account {AccountId} en bordspel {BoardGameId}",
                accountId, boardGameId);
            throw;
        }
        row.Status = "applied";
        row.CandidatesJson = null;
        db.BoardgamePhotoCandidates.RemoveRange(await db.BoardgamePhotoCandidates.Where(x =>
            x.AccountId == accountId && x.BoardGameId == boardGameId).ToListAsync());
        await db.SaveChangesAsync();
    }

    public async Task DismissAsync(int boardGameId)
    {
        await defaults.RequireAdminAsync();
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var row = await db.BoardgamePhotoSearches.SingleOrDefaultAsync(x =>
            x.AccountId == accountId && x.BoardGameId == boardGameId && x.Status == "suggested")
            ?? throw new InvalidOperationException("Dit voorstel is niet beschikbaar.");
        row.Status = "dismissed";
        row.CandidatesJson = null;
        db.BoardgamePhotoCandidates.RemoveRange(await db.BoardgamePhotoCandidates.Where(x =>
            x.AccountId == accountId && x.BoardGameId == boardGameId).ToListAsync());
        await db.SaveChangesAsync();
    }

    public async Task<int> RetryUnmatchedAsync()
    {
        await defaults.RequireAdminAsync();
        var accountId = await account.GetAccountIdAsync();
        await using var db = await dbFactory.CreateDbContextAsync();
        var rows = await db.BoardgamePhotoSearches.Where(x => x.AccountId == accountId
            && (x.Status == "no-match" || x.Status == "error" || x.Status == "dismissed")
            && !db.Boardgames.Any(game => game.Id == x.BoardGameId
                && game.DefaultPhoto != null && game.DefaultPhotoContentType != null))
            .ToListAsync();
        foreach (var row in rows)
        {
            row.Status = "pending";
            row.LastAttemptUtc = null;
            row.Error = null;
        }
        await db.SaveChangesAsync();
        return rows.Count;
    }
}
