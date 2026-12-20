using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.Web.Services;

public sealed partial class BoardgamePhotoSearchWorker
{
    private async Task SaveReachableExpansionCandidatesAsync(MeepleDbContext db,
        ExpansionPhotoSearch row, IReadOnlyList<PhotoCandidate> candidates, CancellationToken ct)
    {
        var names = await db.GameExpansions.Where(x => x.Id == row.ExpansionId)
            .Select(x => new { x.Name, BoardGameName = x.BoardGame.Name }).SingleAsync(ct);
        var selection = await SelectReachableCandidatesAsync(
            ExpansionTerm(names.BoardGameName, names.Name), candidates, ct);
        foreach (var (candidate, bytes) in selection.Selected)
        {
            db.ExpansionPhotoCandidates.Add(new()
            {
                AccountId = row.AccountId,
                ExpansionId = row.ExpansionId,
                SourceUrl = candidate.SourceUrl,
                Image = bytes,
                ContentType = BoardgamePhotoService.DetectContentType(bytes)!
            });
        }

        logger.LogInformation("Fotoselectie voor uitbreiding {ExpansionId}: {Found} links, {Plain} egale en {Other} overige bereikbare foto's, {Failed} mislukte downloads",
            row.ExpansionId, candidates.Count, selection.PlainCount, selection.OtherCount, selection.DownloadFailures);
        await db.Entry(row).ReloadAsync(ct);
        if (row.Status is not ("pending" or "suggested") ||
            await db.GameExpansions.AnyAsync(x => x.Id == row.ExpansionId && x.Photo != null, ct))
        {
            foreach (var candidate in db.ExpansionPhotoCandidates.Local.Where(x =>
                x.AccountId == row.AccountId && x.ExpansionId == row.ExpansionId).ToList())
            {
                db.Entry(candidate).State = EntityState.Detached;
            }

            if (row.Status is "pending" or "suggested")
            {
                row.Status = "applied";
                row.CandidatesJson = null;
                row.Error = null;
                await db.SaveChangesAsync(ct);
            }
            return;
        }
        row.CandidatesJson = null;
        row.Status = selection.Selected.Count == 0 ? "no-match" : "suggested";
        row.Error = selection.Selected.Count > 0 ? null : candidates.Count == 0
            ? "Geen afbeelding met herkenbare uitbreidingsnaam in de zoekresultaten."
            : selection.DownloadFailures > 0 ? "Afbeeldingsservers blokkeerden de gevonden links of leverden geen bruikbaar bestand."
            : "Geen bereikbare uitbreidingsafbeelding gevonden.";
        await db.SaveChangesAsync(ct);
    }

    private async Task SaveReachableCandidatesAsync(MeepleDbContext db,
        MeepleOS.DataLayer.Data.Models.BoardgamePhotoSearch row,
        IReadOnlyList<PhotoCandidate> candidates, CancellationToken ct)
    {
        var gameName = await db.Boardgames.Where(x => x.Id == row.BoardGameId)
            .Select(x => x.Name).SingleAsync(ct);
        var selection = await SelectReachableCandidatesAsync(gameName, candidates, ct);
        var selected = selection.Selected;
        foreach (var (candidate, bytes) in selected)
        {
            db.BoardgamePhotoCandidates.Add(new()
            {
                AccountId = row.AccountId,
                BoardGameId = row.BoardGameId,
                SourceUrl = candidate.SourceUrl,
                Image = bytes,
                ContentType = BoardgamePhotoService.DetectContentType(bytes)!
            });
        }

        logger.LogInformation("Fotoselectie voor bordspel {BoardGameId}: {Found} links, {Plain} egale en {Other} overige bereikbare foto's, {Failed} mislukte downloads",
            row.BoardGameId, candidates.Count, selection.PlainCount, selection.OtherCount, selection.DownloadFailures);
        await db.Entry(row).ReloadAsync(ct);
        if (row.Status is not ("pending" or "suggested"))
        {
            foreach (var candidate in db.BoardgamePhotoCandidates.Local.Where(x =>
                x.AccountId == row.AccountId && x.BoardGameId == row.BoardGameId).ToList())
            {
                db.Entry(candidate).State = EntityState.Detached;
            }

            return;
        }
        if (await db.Boardgames.AnyAsync(x => x.Id == row.BoardGameId
            && x.DefaultPhoto != null && x.DefaultPhotoContentType != null, ct))
        {
            foreach (var candidate in db.BoardgamePhotoCandidates.Local.Where(x =>
                x.AccountId == row.AccountId && x.BoardGameId == row.BoardGameId).ToList())
            {
                db.Entry(candidate).State = EntityState.Detached;
            }

            row.Status = "applied";
            row.CandidatesJson = null;
            row.Error = null;
            await db.SaveChangesAsync(ct);
            return;
        }
        row.CandidatesJson = null;
        row.Status = selected.Count == 0 ? "no-match" : "suggested";
        row.Error = selected.Count > 0 ? null : candidates.Count == 0
            ? "Geen afbeelding met herkenbare spelnaam in de zoekresultaten."
            : selection.DownloadFailures > 0 ? "Afbeeldingsservers blokkeerden de gevonden links of leverden geen bruikbaar bestand."
            : "Geen bereikbare spelafbeelding gevonden.";
        await db.SaveChangesAsync(ct);
    }

    private async Task<CandidateSelection> SelectReachableCandidatesAsync(
        string targetName, IReadOnlyList<PhotoCandidate> candidates, CancellationToken ct)
    {
        var plain = new List<(PhotoCandidate Candidate, byte[] Bytes)>();
        var other = new List<(PhotoCandidate Candidate, byte[] Bytes)>();
        var fallback = new List<(PhotoCandidate Candidate, byte[] Bytes)>();
        var downloadFailures = 0;
        foreach (var candidate in candidates.Where(x => IsAllowedImage(x.ImageUrl) && IsAllowedSource(x.SourceUrl)).Take(15))
        {
            if (!BoardgameCoverCandidateFilter.MatchesBoxDescription(
                targetName, candidate.ImageUrl, candidate.Description))
            {
                continue;
            }

            try
            {
                var bytes = await PhotoCandidateDownloader.DownloadAsync(candidate.ImageUrl, ct);
                if (BoardgameCoverCandidateFilter.HasPlainBackground(bytes))
                {
                    plain.Add((candidate, bytes));
                }
                else if (BoardgameCoverCandidateFilter.HasBoxClue(candidate.ImageUrl, candidate.Description))
                {
                    other.Add((candidate, bytes));
                }
                else
                {
                    fallback.Add((candidate, bytes));
                }

                if (plain.Count == 3)
                {
                    break;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or ArgumentException or TaskCanceledException)
            {
                downloadFailures++;
                logger.LogInformation("Afbeeldingslink overgeslagen voor {TargetName}: {Reason}", targetName, ex.Message);
            }
        }
        // A non-plain image is only a last resort. Do not pad a good suggestion
        // with tabletop or editorial images merely to reach three options.
        var selected = plain.Count > 0 ? plain.Take(3).ToList()
            : other.Count > 0 ? other.Take(2).ToList()
            : fallback.Take(1).ToList();
        return new CandidateSelection(selected, plain.Count, other.Count, downloadFailures);
    }

    private sealed record CandidateSelection(List<(PhotoCandidate Candidate, byte[] Bytes)> Selected,
        int PlainCount, int OtherCount, int DownloadFailures);
}
