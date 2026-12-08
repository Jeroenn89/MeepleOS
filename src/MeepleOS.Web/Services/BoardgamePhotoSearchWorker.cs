using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MeepleOS.DataLayer.Data.Context;
using MeepleOS.DataLayer.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace MeepleOS.Web.Services;

public sealed class BoardgamePhotoSearchWorker(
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
                    await ProcessNextAsync(stoppingToken);
                await Task.Delay(TimeSpan.FromSeconds(4), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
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
            if (await ProcessNextExpansionAsync(db, adminIds, now, ct)) preferExpansion = false;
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
        if (row is null) return false;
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

    private async Task SaveReachableExpansionCandidatesAsync(MeepleDbContext db,
        ExpansionPhotoSearch row, IReadOnlyList<PhotoCandidate> candidates, CancellationToken ct)
    {
        var names = await db.GameExpansions.Where(x => x.Id == row.ExpansionId)
            .Select(x => new { x.Name, BoardGameName = x.BoardGame.Name }).SingleAsync(ct);
        var selection = await SelectReachableCandidatesAsync(
            ExpansionTerm(names.BoardGameName, names.Name), candidates, ct);
        foreach (var (candidate, bytes) in selection.Selected)
            db.ExpansionPhotoCandidates.Add(new()
            {
                AccountId = row.AccountId,
                ExpansionId = row.ExpansionId,
                SourceUrl = candidate.SourceUrl,
                Image = bytes,
                ContentType = BoardgamePhotoService.DetectContentType(bytes)!
            });
        logger.LogInformation("Fotoselectie voor uitbreiding {ExpansionId}: {Found} links, {Plain} egale en {Other} overige bereikbare foto's, {Failed} mislukte downloads",
            row.ExpansionId, candidates.Count, selection.PlainCount, selection.OtherCount, selection.DownloadFailures);
        await db.Entry(row).ReloadAsync(ct);
        if (row.Status is not ("pending" or "suggested") ||
            await db.GameExpansions.AnyAsync(x => x.Id == row.ExpansionId && x.Photo != null, ct))
        {
            foreach (var candidate in db.ExpansionPhotoCandidates.Local.Where(x =>
                x.AccountId == row.AccountId && x.ExpansionId == row.ExpansionId).ToList())
                db.Entry(candidate).State = EntityState.Detached;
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
            db.BoardgamePhotoCandidates.Add(new()
            {
                AccountId = row.AccountId,
                BoardGameId = row.BoardGameId,
                SourceUrl = candidate.SourceUrl,
                Image = bytes,
                ContentType = BoardgamePhotoService.DetectContentType(bytes)!
            });
        logger.LogInformation("Fotoselectie voor bordspel {BoardGameId}: {Found} links, {Plain} egale en {Other} overige bereikbare foto's, {Failed} mislukte downloads",
            row.BoardGameId, candidates.Count, selection.PlainCount, selection.OtherCount, selection.DownloadFailures);
        await db.Entry(row).ReloadAsync(ct);
        if (row.Status is not ("pending" or "suggested"))
        {
            foreach (var candidate in db.BoardgamePhotoCandidates.Local.Where(x =>
                x.AccountId == row.AccountId && x.BoardGameId == row.BoardGameId).ToList())
                db.Entry(candidate).State = EntityState.Detached;
            return;
        }
        if (await db.Boardgames.AnyAsync(x => x.Id == row.BoardGameId
            && x.DefaultPhoto != null && x.DefaultPhotoContentType != null, ct))
        {
            foreach (var candidate in db.BoardgamePhotoCandidates.Local.Where(x =>
                x.AccountId == row.AccountId && x.BoardGameId == row.BoardGameId).ToList())
                db.Entry(candidate).State = EntityState.Detached;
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
                targetName, candidate.ImageUrl, candidate.Description)) continue;
            try
            {
                var bytes = await PhotoCandidateDownloader.DownloadAsync(candidate.ImageUrl, ct);
                if (BoardgameCoverCandidateFilter.HasPlainBackground(bytes))
                    plain.Add((candidate, bytes));
                else if (BoardgameCoverCandidateFilter.HasBoxClue(candidate.ImageUrl, candidate.Description))
                    other.Add((candidate, bytes));
                else fallback.Add((candidate, bytes));
                if (plain.Count == 3) break;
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

    internal Task<List<PhotoCandidate>> SearchAsync(string gameName, CancellationToken ct) =>
        SearchAsync(new PhotoSearchTarget(gameName,
            $"{gameName} board game box front cover isolated white background", null), ct);

    internal Task<List<PhotoCandidate>> SearchExpansionAsync(string boardGameName, string expansionName,
        CancellationToken ct)
    {
        var term = ExpansionTerm(boardGameName, expansionName);
        return SearchAsync(new PhotoSearchTarget(term,
            $"{boardGameName} {term} board game expansion box front cover isolated white background",
            boardGameName), ct);
    }

    private static string ExpansionTerm(string boardGameName, string expansionName)
    {
        if (!expansionName.StartsWith(boardGameName, StringComparison.OrdinalIgnoreCase))
            return expansionName;
        var remainder = expansionName[boardGameName.Length..].TrimStart(' ', ':', '-', '–', '—');
        return remainder.Length > 0 ? remainder : expansionName;
    }

    private async Task<List<PhotoCandidate>> SearchAsync(PhotoSearchTarget target, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.tavily.com/search")
        {
            Content = JsonContent.Create(new
            {
                query = target.Query,
                search_depth = "basic",
                max_results = 10,
                include_images = true,
                include_image_descriptions = true,
                include_answer = false,
                include_raw_content = false,
                auto_parameters = false
            })
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",
            Environment.GetEnvironmentVariable("TAVILY_API_KEY"));
        using var response = await clients.CreateClient().SendAsync(request, ct);
        if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.PaymentRequired)
            throw new PhotoSearchLimitException(response.StatusCode == HttpStatusCode.PaymentRequired);
        response.EnsureSuccessStatusCode();
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var candidates = new List<PhotoCandidate>();
        if (json.RootElement.TryGetProperty("results", out var results) && results.ValueKind == JsonValueKind.Array)
        {
            foreach (var result in results.EnumerateArray())
            {
                if (!result.TryGetProperty("title", out var title)
                    || !MatchesTitle(title.GetString() ?? "", target.PrimaryName)
                    || (target.ParentName is not null && !MatchesTitle(title.GetString() ?? "", target.ParentName))
                    || !result.TryGetProperty("url", out var source)
                    || !IsAllowedSource(source.GetString())) continue;
                if (result.TryGetProperty("images", out var images) && images.ValueKind == JsonValueKind.Array)
                    AddImages(images, source.GetString()!, target.PrimaryName, null, candidates);
            }
        }
        // Top-level images can add alternatives when page-linked images are poor.
        // Without a source page, their own metadata must identify the game and box.
        if (json.RootElement.TryGetProperty("images", out var topLevelImages)
            && topLevelImages.ValueKind == JsonValueKind.Array)
            AddImages(topLevelImages, null, target.PrimaryName, target.ParentName, candidates);
        return candidates.DistinctBy(x => x.ImageUrl).Take(30).ToList();
    }

    private static void AddImages(JsonElement images, string? sourceUrl, string gameName,
        string? parentName, List<PhotoCandidate> candidates)
    {
        var ranked = new List<(string Url, string? Description, int Score)>();
        foreach (var image in images.EnumerateArray())
        {
            var url = image.ValueKind == JsonValueKind.String ? image.GetString()
                : image.ValueKind == JsonValueKind.Object && image.TryGetProperty("url", out var property)
                    ? property.GetString() : null;
            if (!IsAllowedImage(url)) continue;
            var description = image.ValueKind == JsonValueKind.Object
                && image.TryGetProperty("description", out var descriptionProperty)
                && descriptionProperty.ValueKind == JsonValueKind.String
                    ? descriptionProperty.GetString() : null;
            if (!BoardgameCoverCandidateFilter.MatchesBoxDescription(gameName, url!, description)) continue;
            if (parentName is not null && !BoardgameCoverCandidateFilter.MatchesBoxDescription(parentName, url!, description)) continue;
            if (sourceUrl is null && !BoardgameCoverCandidateFilter.HasBoxClue(url!, description)) continue;
            var path = Uri.UnescapeDataString(new Uri(url!).AbsolutePath).ToLowerInvariant();
            var score = path.Contains("cover") || path.Contains("doos") || path.Contains("box") ? 2 : 1;
            ranked.Add((url!, description, score));
        }
        candidates.AddRange(ranked.OrderByDescending(x => x.Score).Take(3)
            .Select(x => new PhotoCandidate(x.Url, sourceUrl ?? x.Url, x.Description)));
    }

    private static bool IsHttps(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps && uri.Port == 443 && string.IsNullOrEmpty(uri.UserInfo);

    private static bool IsAllowedSource(string? value) => IsHttps(value) && !IsVideoHost(value!);
    private static bool IsAllowedImage(string? value) => IsHttps(value) && !IsVideoHost(value!);

    private static bool IsVideoHost(string value)
    {
        var host = new Uri(value).Host.ToLowerInvariant();
        return new[] { "youtube.com", "youtu.be", "ytimg.com", "vimeo.com", "tiktok.com" }
            .Any(domain => host == domain || host.EndsWith('.' + domain, StringComparison.Ordinal));
    }

    private static bool MatchesTitle(string title, string name)
    {
        static string Normalize(string value) => new(value.Replace("&", " en ").ToLowerInvariant()
            .Where(char.IsLetterOrDigit).ToArray());
        var needle = Normalize(name);
        return needle.Length >= 4 && Normalize(title).Contains(needle, StringComparison.Ordinal);
    }

    private sealed class PhotoSearchLimitException(bool monthly) : Exception
    {
        public bool Monthly { get; } = monthly;
    }

    private sealed record PhotoSearchTarget(string PrimaryName, string Query, string? ParentName);
}
