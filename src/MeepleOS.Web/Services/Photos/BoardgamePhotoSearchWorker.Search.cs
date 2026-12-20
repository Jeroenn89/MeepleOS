using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace MeepleOS.Web.Services;

public sealed partial class BoardgamePhotoSearchWorker
{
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
        {
            return expansionName;
        }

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
        {
            throw new PhotoSearchLimitException(response.StatusCode == HttpStatusCode.PaymentRequired);
        }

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
                    || !IsAllowedSource(source.GetString()))
                {
                    continue;
                }

                if (result.TryGetProperty("images", out var images) && images.ValueKind == JsonValueKind.Array)
                {
                    AddImages(images, source.GetString()!, target.PrimaryName, null, candidates);
                }
            }
        }
        // Top-level images can add alternatives when page-linked images are poor.
        // Without a source page, their own metadata must identify the game and box.
        if (json.RootElement.TryGetProperty("images", out var topLevelImages)
            && topLevelImages.ValueKind == JsonValueKind.Array)
        {
            AddImages(topLevelImages, null, target.PrimaryName, target.ParentName, candidates);
        }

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
            if (!IsAllowedImage(url))
            {
                continue;
            }

            var description = image.ValueKind == JsonValueKind.Object
                && image.TryGetProperty("description", out var descriptionProperty)
                && descriptionProperty.ValueKind == JsonValueKind.String
                    ? descriptionProperty.GetString() : null;
            if (!BoardgameCoverCandidateFilter.MatchesBoxDescription(gameName, url!, description))
            {
                continue;
            }

            if (parentName is not null && !BoardgameCoverCandidateFilter.MatchesBoxDescription(parentName, url!, description))
            {
                continue;
            }

            if (sourceUrl is null && !BoardgameCoverCandidateFilter.HasBoxClue(url!, description))
            {
                continue;
            }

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
