using MeepleOS.BusinessLayer.Services;
using MeepleOS.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
namespace MeepleOS.Web.Components.Pages;

public partial class ExpansionProfile
{
    [Parameter] public int Id { get; set; }
    [Inject] private ILogger<ExpansionProfile> Logger { get; set; } = null!;
    private GameExpansionResult? expansion;
    private List<GameSessionResult> history = [];
    private List<ChartItem> trend = [];
    private List<ChartItem> participants = [];
    private List<PlayerStatistics> playerStatistics = [];
    private HashSet<int> playerPhotoIds = [];
    private ExpansionPhotoState photoState = new(false, false);
    private bool hasPhoto => photoState.HasOwnPhoto || photoState.HasDefaultPhoto;
    private bool photoBusy;
    private bool updatingCollection;
    private string? collectionError;
    private bool confirmDelete;
    private bool photoError;
    private string? photoMessage;
    private string? backgroundPreviewUrl;
    private int photoInputVersion;
    private string PhotoUrl => $"/expansions/cover/{Id}?v={photoInputVersion}";

    protected override async Task OnParametersSetAsync()
    {
        expansion = (await Expansions.GetAllAsync()).FirstOrDefault(x => x.Id == Id);
        if (expansion is null) return;
        photoState = await Photos.GetStateAsync(Id);
        backgroundPreviewUrl = null;
        history = (await Sessions.GetAllAsync(boardGameId: expansion.BoardGameId))
            .Where(x => x.Expansions.Any(e => e.Id == Id))
            .OrderByDescending(x => x.PlayedAt).ThenByDescending(x => x.Id).ToList();
        playerPhotoIds = history.Count == 0 ? [] : await PlayerPhotos.GetAvailablePlayerIdsAsync();
        trend = history.GroupBy(x => x.PlayedAt.ToString("yyyy-MM"))
            .OrderBy(x => x.Key).Select(x => new ChartItem(x.Key, x.Count())).ToList();
        playerStatistics = history.SelectMany(x => x.Players)
            .GroupBy(x => x.PlayerId)
            .Select(group => new PlayerStatistics(group.Key, group.First().PlayerName,
                group.Count(), group.Count(player => player.IsWinner),
                100d * group.Count(player => player.IsWinner) / group.Count()))
            .OrderByDescending(player => player.Wins).ToList();
        participants = playerStatistics.OrderByDescending(player => player.Plays).Take(10)
            .Select(player => new ChartItem(player.PlayerName, player.Plays, player.PlayerId)).ToList();
    }

    private static string PlayerProfileHref(ChartItem item) => $"/players/{item.TargetId}";

    private async Task ToggleCollection()
    {
        if (expansion is null || updatingCollection) return;
        updatingCollection = true;
        collectionError = null;
        try
        {
            expansion = expansion.IsOwned
                ? await Expansions.RemoveFromCollectionAsync(Id)
                : await Expansions.AddToCollectionAsync(Id);
        }
        catch (Exception) { collectionError = "Bijwerken van je collectie is niet gelukt."; }
        finally { updatingCollection = false; }
    }

    private async Task UploadPhoto(InputFileChangeEventArgs args)
    {
        if (photoBusy) return;
        photoBusy = true;
        photoMessage = null;
        try
        {
            if (args.File.Size > BoardgamePhotoService.MaxUploadBytes)
                throw new ArgumentException("Kies een afbeelding van maximaal 25 MB.");
            var type = args.File.ContentType is "image/png" or "image/webp" ? "image/png" : "image/jpeg";
            IBrowserFile? resized = null;
            foreach (var side in new[] { 900, 750, 600, 450 })
            {
                var candidate = await args.File.RequestImageFileAsync(type, side, side);
                if (candidate.Size > BoardgamePhotoService.MaxStoredBytes) continue;
                resized = candidate;
                break;
            }
            if (resized is null) throw new ArgumentException("De verwerkte afbeelding is te groot.");
            await using var stream = resized.OpenReadStream(BoardgamePhotoService.MaxStoredBytes);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            await Photos.SetOwnAsync(Id, buffer.ToArray());
            photoState = photoState with { HasOwnPhoto = true };
            backgroundPreviewUrl = null;
            photoMessage = "Foto opgeslagen.";
            photoError = false;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Uitbreidingsfoto opslaan mislukt voor {ExpansionId}", Id);
            photoMessage = ex is ArgumentException ? ex.Message : "De afbeelding kon niet worden verwerkt.";
            photoError = true;
        }
        finally { photoBusy = false; photoInputVersion++; }
    }

    private async Task RemovePhoto()
    {
        if (photoBusy) return;
        photoBusy = true;
        try
        {
            await Photos.RemoveOwnAsync(Id);
            photoState = photoState with { HasOwnPhoto = false };
            backgroundPreviewUrl = null;
            confirmDelete = false;
            photoMessage = photoState.HasDefaultPhoto ? "Standaardafbeelding hersteld." : "Eigen afbeelding verwijderd.";
            photoError = false;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Uitbreidingsfoto verwijderen mislukt voor {ExpansionId}", Id);
            photoMessage = "Foto verwijderen is niet gelukt.";
            photoError = true;
        }
        finally { photoBusy = false; photoInputVersion++; }
    }

    private async Task PreviewBackgroundRemoval()
    {
        if (photoBusy || !photoState.HasOwnPhoto) return;
        photoBusy = true;
        photoMessage = null;
        try
        {
            var result = await Js.InvokeAsync<BackgroundRemovalResult>("meeplePhotoBackground.remove", PhotoUrl);
            backgroundPreviewUrl = result.Status == "ok" ? result.DataUrl : null;
            photoMessage = result.Status switch
            {
                "ok" => null,
                "no-background" => "Geen egale achtergrond gevonden bij deze foto.",
                "too-much" => "Er zou te veel van de afbeelding verdwijnen.",
                "too-large" => "De transparante afbeelding is te groot. Kies een kleinere foto.",
                _ => throw new InvalidOperationException("Onbekend resultaat van de achtergrondbewerking.")
            };
            photoError = false;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Achtergrondbewerking mislukt voor uitbreiding {ExpansionId}", Id);
            photoMessage = "De achtergrond kon niet worden verwijderd.";
            photoError = true;
        }
        finally { photoBusy = false; }
    }

    private void CloseBackgroundPreview() => backgroundPreviewUrl = null;

    private async Task SaveBackgroundRemoval()
    {
        if (photoBusy || backgroundPreviewUrl is null) return;
        photoBusy = true;
        photoMessage = null;
        try
        {
            const string prefix = "data:image/png;base64,";
            if (!backgroundPreviewUrl.StartsWith(prefix, StringComparison.Ordinal))
                throw new ArgumentException("De bewerkte afbeelding is ongeldig.");
            await Photos.SetOwnWithoutBackgroundAsync(Id,
                Convert.FromBase64String(backgroundPreviewUrl[prefix.Length..]));
            photoInputVersion++;
            backgroundPreviewUrl = null;
            photoMessage = "Achtergrond verwijderd.";
            photoError = false;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Bewerkte uitbreidingsfoto opslaan mislukt voor {ExpansionId}", Id);
            photoMessage = ex is ArgumentException ? ex.Message : "De bewerkte afbeelding kon niet worden opgeslagen.";
            photoError = true;
        }
        finally { photoBusy = false; }
    }

    private sealed record BackgroundRemovalResult(string Status, string? DataUrl);
}
