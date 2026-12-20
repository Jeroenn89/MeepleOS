using System.Text.Json;
using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.Web.Services;

public sealed partial class BoardgamePhotoSearchWorker(
    IDbContextFactory<MeepleDbContext> dbFactory, IHttpClientFactory clients,
    ILogger<BoardgamePhotoSearchWorker> logger) : BackgroundService
{
    private DateTime pausedUntilUtc;
    private bool preferExpansion;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The database is migrated by Program before the hosted service begins.
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TAVILY_API_KEY"))
                    && DateTime.UtcNow >= pausedUntilUtc)
                {
                    await ProcessNextAsync(stoppingToken);
                }

                await Task.Delay(TimeSpan.FromSeconds(4), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Zoeken naar spelafbeeldingen is tijdelijk onderbroken");
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            }
        }
    }

    private async Task ProcessNextAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var adminIds = db.UserRoles.Join(db.Roles.Where(role => role.Name == "Admin"),
            assignment => assignment.RoleId, role => role.Id, (assignment, role) => assignment.UserId);
        if (preferExpansion && await ProcessNextExpansionAsync(db, adminIds, now, ct))
        {
            preferExpansion = false;
            return;
        }
        var oldSuggestion = await db.BoardgamePhotoSearches
            .Where(x => adminIds.Contains(x.AccountId) && x.Status == "suggested" && x.CandidatesJson != null)
            .OrderBy(x => x.BoardGameId).FirstOrDefaultAsync(ct);
        if (oldSuggestion is not null)
        {
            var oldCandidates = JsonSerializer.Deserialize<List<PhotoCandidate>>(oldSuggestion.CandidatesJson!) ?? [];
            await SaveReachableCandidatesAsync(db, oldSuggestion, oldCandidates, ct);
            preferExpansion = true;
            return;
        }
        var row = await db.BoardgamePhotoSearches.Include(x => x.BoardGame)
            .Where(x => adminIds.Contains(x.AccountId) && x.Status == "pending"
                && (x.LastAttemptUtc == null || x.LastAttemptUtc < now.AddHours(-1)))
            .OrderBy(x => x.LastAttemptUtc).ThenBy(x => x.BoardGameId).FirstOrDefaultAsync(ct);
        if (row is null)
        {
            if (await ProcessNextExpansionAsync(db, adminIds, now, ct))
            {
                preferExpansion = false;
            }

            return;
        }
        preferExpansion = true;
        if (await db.Boardgames.AnyAsync(x => x.Id == row.BoardGameId && x.DefaultPhoto != null, ct))
        {
            row.Status = "applied";
            await db.SaveChangesAsync(ct);
            return;
        }

        row.LastAttemptUtc = now;
        row.Attempts++;
        db.BoardgamePhotoSearchAttempts.Add(new() { StartedUtc = now });
        await db.SaveChangesAsync(ct); // Record the attempt before the request, including after a crash.
        try
        {
            var candidates = await SearchAsync(row.BoardGame.Name, ct);
            await SaveReachableCandidatesAsync(db, row, candidates, ct);
        }
        catch (PhotoSearchLimitException ex)
        {
            pausedUntilUtc = ex.Monthly
                ? new DateTime(now.Year, now.Month, 1).AddMonths(1)
                : now.AddHours(1);
            row.Error = "Zoeklimiet bereikt; de taak probeert het later opnieuw.";
            await db.SaveChangesAsync(ct);
            logger.LogWarning("Tavily-limiet bereikt bij het zoeken van een afbeelding voor {BoardGameId}", row.BoardGameId);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            row.Status = "error";
            row.Error = "Zoeken mislukt. Probeer het later opnieuw.";
            await db.SaveChangesAsync(ct);
            logger.LogWarning(ex, "Afbeelding zoeken mislukt voor bordspel {BoardGameId}", row.BoardGameId);
        }
    }

    private async Task<bool> ProcessNextExpansionAsync(MeepleDbContext db, IQueryable<string> adminIds,
        DateTime now, CancellationToken ct)
    {
        var oldSuggestion = await db.ExpansionPhotoSearches
            .Where(x => adminIds.Contains(x.AccountId) && x.Status == "suggested" && x.CandidatesJson != null)
            .OrderBy(x => x.ExpansionId).FirstOrDefaultAsync(ct);
        if (oldSuggestion is not null)
        {
            var oldCandidates = JsonSerializer.Deserialize<List<PhotoCandidate>>(oldSuggestion.CandidatesJson!) ?? [];
            await SaveReachableExpansionCandidatesAsync(db, oldSuggestion, oldCandidates, ct);
            return true;
        }
        var row = await db.ExpansionPhotoSearches.Include(x => x.Expansion).ThenInclude(x => x.BoardGame)
            .Where(x => adminIds.Contains(x.AccountId) && x.Status == "pending"
                && (x.LastAttemptUtc == null || x.LastAttemptUtc < now.AddHours(-1)))
            .OrderBy(x => x.LastAttemptUtc).ThenBy(x => x.ExpansionId).FirstOrDefaultAsync(ct);
        if (row is null)
        {
            return false;
        }

        if (row.Expansion.Photo is not null)
        {
            row.Status = "applied";
            await db.SaveChangesAsync(ct);
            return true;
        }
        row.LastAttemptUtc = now;
        row.Attempts++;
        db.BoardgamePhotoSearchAttempts.Add(new() { StartedUtc = now });
        await db.SaveChangesAsync(ct);
        try
        {
            var candidates = await SearchExpansionAsync(row.Expansion.BoardGame.Name, row.Expansion.Name, ct);
            await SaveReachableExpansionCandidatesAsync(db, row, candidates, ct);
        }
        catch (PhotoSearchLimitException ex)
        {
            pausedUntilUtc = ex.Monthly
                ? new DateTime(now.Year, now.Month, 1).AddMonths(1) : now.AddHours(1);
            row.Error = "Zoeklimiet bereikt; de taak probeert het later opnieuw.";
            await db.SaveChangesAsync(ct);
            logger.LogWarning("Tavily-limiet bereikt bij het zoeken van een afbeelding voor uitbreiding {ExpansionId}", row.ExpansionId);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            row.Status = "error";
            row.Error = "Zoeken mislukt. Probeer het later opnieuw.";
            await db.SaveChangesAsync(ct);
            logger.LogWarning(ex, "Afbeelding zoeken mislukt voor uitbreiding {ExpansionId}", row.ExpansionId);
        }
        return true;
    }
}
