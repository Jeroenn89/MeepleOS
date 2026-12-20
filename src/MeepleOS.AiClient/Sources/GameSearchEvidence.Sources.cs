using System.Text.RegularExpressions;

namespace MeepleOS.AiClient;

internal static partial class GameSearchEvidence
{
    public static GameSearchHit? PreferredSource(IReadOnlyList<GameSearchHit> hits, int value, string fact)
    {
        var decision = Resolve(hits, fact);
        if (decision.Value == value)
        {
            return decision.Sources.FirstOrDefault();
        }

        return decision.Value is null && decision.Candidates.Count == 0
            ? hits.Where(hit => SupportsHit(hit, value, fact)).OrderByDescending(Rank).FirstOrDefault()
            : null;
    }

    public static string Summary(IReadOnlyList<GameSearchHit> hits) => string.Join("; ",
        new[] { "minimumaantal spelers", "maximumaantal spelers", "speelduur" }.Select(fact =>
        {
            var decision = Resolve(hits, fact);
            return decision.Value is { } value
                ? $"{fact}={value} ({decision.Reason}, {decision.Sources[0].Url})"
                : $"{fact}=onbekend ({decision.Reason})";
        }));

    private static int Rank(GameSearchHit hit)
    {
        if (IsBgg(hit))
        {
            return Regex.IsMatch(new Uri(hit.Url).AbsolutePath,
            @"^/boardgame/\d+(?:/[^/]+)?/?$", RegexOptions.IgnoreCase) ? 4 : 1;
        }

        if (!Uri.TryCreate(hit.Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return -1;
        }

        var host = uri.Host.ToLowerInvariant();
        if (host.StartsWith("publisher.") || Regex.IsMatch(hit.Title, @"\b(?:official\s+publisher|publisher|uitgever)\b", RegexOptions.IgnoreCase)
            || new[] { "hasbro.com", "amigo-spiele.de", "amigo.games", "ravensburger.com", "ravensburger.de",
                "999games.nl", "oinkgames.com", "asmodee.com", "daysofwonder.com" }
                .Any(domain => host == domain || host.EndsWith('.' + domain)))
        {
            return 3;
        }

        if (new[] { "boardgameatlas.com", "boardgameoracle.com", "ludopedia.com.br" }
            .Any(domain => host == domain || host.EndsWith('.' + domain)))
        {
            return 2;
        }

        return 0;
    }

    public static bool IsTrustedSource(GameSearchHit hit) => Rank(hit) is 4 or 3 or 2;

    public static bool IsPublisherSource(GameSearchHit hit) => Rank(hit) == 3;

    private static string TierName(int rank) => rank switch
    {
        4 => "BoardGameGeek",
        3 => "uitgever",
        2 => "bordspellendatabase",
        1 => "BoardGameGeek-subpagina",
        _ => "overige bronnen"
    };

    private static int Strength(GameSearchHit hit, string fact)
    {
        if (HasProductFact(hit, fact))
        {
            return 5;
        }

        if (fact == "speelduur")
        {
            return DurationLabel.IsMatch(hit.Content) ? 3 : 1;
        }

        return Regex.IsMatch(hit.Content, @"\b(?:players?|spelers?)\s*:|\b(?:minimum|maximum|minimaal|maximaal)\b",
            RegexOptions.IgnoreCase) ? 3 : 2;
    }

    public static string Context(IReadOnlyList<GameSearchHit> hits) => string.Join("\n", hits.Take(4).Select(hit =>
        $"Bron: {hit.Title} ({hit.Url}); productspecificaties: {hit.ProductFacts ?? "niet afzonderlijk gevonden"}. "
        + $"Paginainhoud: {hit.Content[..Math.Min(hit.Content.Length, 5000)]}"));

    private static bool HasProductFact(GameSearchHit hit, string fact) => hit.ProductFacts is { } productFacts
        && productFacts.Contains(fact == "speelduur" ? "Speelduur:" : "Spelers:", StringComparison.Ordinal);

    private static bool IsBgg(GameSearchHit hit) => Uri.TryCreate(hit.Url, UriKind.Absolute, out var uri)
        && (uri.Host.Equals("boardgamegeek.com", StringComparison.OrdinalIgnoreCase)
            || uri.Host.Equals("www.boardgamegeek.com", StringComparison.OrdinalIgnoreCase))
        && Regex.IsMatch(uri.AbsolutePath, @"^/boardgame/\d+(?:/|$)", RegexOptions.IgnoreCase);
}
