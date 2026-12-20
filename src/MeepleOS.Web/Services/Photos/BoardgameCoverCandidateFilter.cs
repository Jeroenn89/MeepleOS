using StbImageSharp;
using System.Text.RegularExpressions;

namespace MeepleOS.Web.Services;

internal static class BoardgameCoverCandidateFilter
{
    private static readonly string[] ExcludedScenes =
    [
        "gameplay", "playthrough", "playing", "unboxing", "unpacked", "components",
        "contents", "setup", "tabletop", "table", "tafel", "speelbord",
        "spelmateriaal", "uitgepakt", "thumbnail", "openbox", "open-box",
        "opendoos", "insidebox", "allcards", "cardslaidout", "spreadout",
        "review", "collage", "infographic", "article", "blogpost"
    ];
    private static readonly string[] BoxClues =
        ["box", "cover", "doos", "verpakking", "packaging", "schachtel", "boite"];
    private static readonly HashSet<string> CommonTitleWords =
        ["de", "het", "een", "the", "and", "en", "van", "voor", "der", "die", "das", "of",
            "editie", "edition", "versie", "version"];
    private static readonly HashSet<string> GenericImageWords =
        ["image", "images", "img", "photo", "picture", "cover", "box", "front", "board",
            "game", "boardgame", "doos", "product", "small", "medium", "large", "thumb",
            "verpakking", "packaging", "version", "edition", "main"];

    internal static bool MatchesBoxDescription(string gameName, string imageUrl, string? description)
    {
        var uri = new Uri(imageUrl);
        var evidence = Uri.UnescapeDataString(uri.AbsolutePath) + " " + description;
        var normalized = Normalize(evidence);
        var titleWords = SplitWords(gameName).Where(x => x.Length >= 3 && !CommonTitleWords.Contains(x)).ToArray();
        var filename = Uri.UnescapeDataString(uri.Segments[^1]);
        var filenameWords = Regex.Split(filename.ToLowerInvariant(), "[^\\p{L}\\p{N}]+")
            .Where(x => x.Length >= 4 && !GenericImageWords.Contains(x) && !x.Any(char.IsDigit)).ToArray();
        var filenameClaimsDifferentGame = BoxClues.Any(x => Normalize(filename).Contains(x))
            && filenameWords.Length > 0 && !filenameWords.Any(titleWords.Contains);
        return titleWords.Length > 0
            && titleWords.All(normalized.Contains)
            && !ExcludedScenes.Any(x => Normalize(filename + " " + description).Contains(x))
            && !filenameClaimsDifferentGame;
    }

    internal static bool HasBoxClue(string imageUrl, string? description) =>
        BoxClues.Any(x => Normalize(Uri.UnescapeDataString(new Uri(imageUrl).AbsolutePath) + " " + description).Contains(x));

    internal static bool HasPlainBackground(byte[] bytes)
    {
        if (BoardgamePhotoService.DetectContentType(bytes) is not ("image/jpeg" or "image/png"))
        {
            return false;
        }

        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            var info = ImageInfo.FromStream(stream);
            if (info is not { } dimensions || dimensions.Width < 240 || dimensions.Height < 240
                || (long)dimensions.Width * dimensions.Height > 8_000_000
                || Math.Max(dimensions.Width, dimensions.Height) > 2 * Math.Min(dimensions.Width, dimensions.Height))
            {
                return false;
            }

            stream.Position = 0;
            var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
            var samples = new List<(byte R, byte G, byte B)>();
            for (var index = 0; index < 32; index++)
            {
                var fraction = (index + 0.5) / 32;
                samples.Add(Pixel(image, fraction, 0.025));
                samples.Add(Pixel(image, fraction, 0.975));
                samples.Add(Pixel(image, 0.025, fraction));
                samples.Add(Pixel(image, 0.975, fraction));
            }
            var best = samples.Max(reference => samples.Count(sample => Near(reference, sample)));
            var corners = new[]
            {
                Pixel(image, 0.025, 0.025), Pixel(image, 0.975, 0.025),
                Pixel(image, 0.025, 0.975), Pixel(image, 0.975, 0.975)
            };
            return best >= samples.Count * 0.90
                && corners.Any(reference => corners.Count(sample => Near(reference, sample)) >= 3);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static (byte R, byte G, byte B) Pixel(ImageResult image, double x, double y)
    {
        var offset = ((int)(y * (image.Height - 1)) * image.Width + (int)(x * (image.Width - 1))) * 4;
        var data = image.Data;
        return (data[offset], data[offset + 1], data[offset + 2]);
    }

    private static bool Near((byte R, byte G, byte B) left, (byte R, byte G, byte B) right) =>
        Math.Abs(left.R - right.R) <= 18 && Math.Abs(left.G - right.G) <= 18
        && Math.Abs(left.B - right.B) <= 18;

    private static IEnumerable<string> SplitWords(string value) =>
        value.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(Normalize).Where(x => x.Length > 0);

    private static string Normalize(string value) =>
        new(value.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
}
