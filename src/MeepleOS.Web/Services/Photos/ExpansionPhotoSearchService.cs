using MeepleOS.BusinessLayer.Services;
using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.Web.Services;

public sealed class ExpansionPhotoSearchService(
    IDbContextFactory<MeepleDbContext> factory, IAccountContext account,
    BoardgameDefaultPhotoService adminPhotos, ExpansionPhotoService photos)
{
    public async Task<int> QueueMissingAsync()
    {
        await adminPhotos.RequireAdminAsync();
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        var missing = await db.GameExpansions.AsNoTracking()
            .Where(x => x.Photo == null || x.PhotoContentType == null)
            .Select(x => x.Id).ToListAsync();
        var existing = (await db.ExpansionPhotoSearches.Where(x => x.AccountId == accountId)
            .ToListAsync()).ToDictionary(x => x.ExpansionId);
        var queued = 0;
        foreach (var id in missing)
        {
            if (!existing.TryGetValue(id, out var row))
            {
                db.ExpansionPhotoSearches.Add(new ExpansionPhotoSearch
                {
                    AccountId = accountId,
                    ExpansionId = id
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
        await adminPhotos.RequireAdminAsync();
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        var expansions = await db.GameExpansions.AsNoTracking()
            .OrderBy(x => x.BoardGame.Name).ThenBy(x => x.Name)
            .Select(x => new
            {
                x.Id,
                x.Name,
                BoardGameName = x.BoardGame.Name,
                HasPhoto = x.Photo != null && x.PhotoContentType != null
            }).ToListAsync();
        var rows = await db.ExpansionPhotoSearches.AsNoTracking()
            .Where(x => x.AccountId == accountId)
            .Select(x => new { x.ExpansionId, x.Status, x.Error }).ToListAsync();
        var candidates = await db.ExpansionPhotoCandidates.AsNoTracking()
            .Where(x => x.AccountId == accountId)
            .Select(x => new { x.ExpansionId, x.Id, x.SourceUrl }).ToListAsync();
        var byRow = rows.ToDictionary(x => x.ExpansionId);
        var byExpansion = candidates.GroupBy(x => x.ExpansionId).ToDictionary(x => x.Key,
            x => (IReadOnlyList<SavedPhotoCandidate>)x.Select(c => new SavedPhotoCandidate(c.Id, c.SourceUrl)).ToList());
        return expansions.Select(expansion =>
        {
            var name = $"{expansion.BoardGameName} · {expansion.Name}";
            if (expansion.HasPhoto)
            {
                return new PhotoSearchItem(expansion.Id, name, "with-photo", [], null);
            }

            if (!byRow.TryGetValue(expansion.Id, out var row))
            {
                return new PhotoSearchItem(expansion.Id, name, "not-queued", [], null);
            }

            var status = row.Status switch
            {
                "applied" or "removed" => "not-queued",
                "suggested" when !byExpansion.ContainsKey(expansion.Id) => "pending",
                _ => row.Status
            };
            return new PhotoSearchItem(expansion.Id, name, status,
                byExpansion.GetValueOrDefault(expansion.Id) ?? [], row.Error);
        }).ToList();
    }

    public async Task ApplyAsync(int expansionId, long candidateId)
    {
        await adminPhotos.RequireAdminAsync();
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        var row = await db.ExpansionPhotoSearches.SingleOrDefaultAsync(x =>
            x.AccountId == accountId && x.ExpansionId == expansionId && x.Status == "suggested")
            ?? throw new InvalidOperationException("Dit voorstel is niet beschikbaar.");
        var candidate = await db.ExpansionPhotoCandidates.SingleOrDefaultAsync(x =>
            x.Id == candidateId && x.AccountId == accountId && x.ExpansionId == expansionId)
            ?? throw new InvalidOperationException("Deze afbeelding hoort niet bij het voorstel.");
        if (await db.GameExpansions.AnyAsync(x => x.Id == expansionId && x.Photo != null))
        {
            throw new InvalidOperationException("Deze uitbreiding heeft inmiddels een foto.");
        }

        await photos.SetDefaultAsync(expansionId, candidate.Image);
        row.Status = "applied";
        row.CandidatesJson = null;
        db.ExpansionPhotoCandidates.RemoveRange(await db.ExpansionPhotoCandidates.Where(x =>
            x.AccountId == accountId && x.ExpansionId == expansionId).ToListAsync());
        await db.SaveChangesAsync();
    }

    public async Task DismissAsync(int expansionId)
    {
        await adminPhotos.RequireAdminAsync();
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        var row = await db.ExpansionPhotoSearches.SingleOrDefaultAsync(x =>
            x.AccountId == accountId && x.ExpansionId == expansionId && x.Status == "suggested")
            ?? throw new InvalidOperationException("Dit voorstel is niet beschikbaar.");
        row.Status = "dismissed";
        row.CandidatesJson = null;
        db.ExpansionPhotoCandidates.RemoveRange(await db.ExpansionPhotoCandidates.Where(x =>
            x.AccountId == accountId && x.ExpansionId == expansionId).ToListAsync());
        await db.SaveChangesAsync();
    }

    public async Task<int> RetryUnmatchedAsync()
    {
        await adminPhotos.RequireAdminAsync();
        var accountId = await account.GetAccountIdAsync();
        await using var db = await factory.CreateDbContextAsync();
        var rows = await db.ExpansionPhotoSearches.Where(x => x.AccountId == accountId
            && (x.Status == "no-match" || x.Status == "error" || x.Status == "dismissed")
            && !db.GameExpansions.Any(expansion => expansion.Id == x.ExpansionId && expansion.Photo != null))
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
