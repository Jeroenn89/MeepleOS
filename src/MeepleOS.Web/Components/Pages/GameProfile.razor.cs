using MeepleOS.BusinessLayer.Services;
using MeepleOS.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace MeepleOS.Web.Components.Pages;

public partial class GameProfile
{
    [Parameter] public int Id { get; set; }

    private BoardgameResult? game;
    private string? photoUrl;
    private BoardgamePhotoState photoState = new(false, false);
    private string? photoMessage;
    private string? backgroundPreviewUrl;
    private bool photoError;
    private bool photoBusy;
    private bool confirmPhotoDelete;
    private bool focusPhotoDeleteDialog;
    private ElementReference cancelPhotoDeleteButton;
    private int photoInputVersion;
    [Inject] private ILogger<GameProfile> Logger { get; set; } = null!;
    [Inject] private IJSRuntime Js { get; set; } = null!;
    private bool updatingCollection;
    private string? collectionError;
    private List<GameSessionResult> history = [];
    private List<GameExpansionResult> expansions = [];
    private HashSet<int> expansionPhotoIds = [];
    private HashSet<int> playerPhotoIds = [];
    private List<PlayerStatistics> percentages = [];
    private List<ChartItem> trend = [];
    private List<ChartItem> participants = [];
    private HighScore? bestScore;

    protected override async Task OnParametersSetAsync()
    {
        game = await Games.GetByIdAsync(Id);
        if (game is null)
            return;

        var photoTask = DefaultPhotos.GetStateAsync(Id);
        var historyTask = Sessions.GetAllAsync(boardGameId: Id);
        var expansionsTask = Expansions.GetAllAsync(Id);
        await Task.WhenAll(photoTask, historyTask, expansionsTask);
        photoState = photoTask.Result;
        photoUrl = photoState.HasOwnPhoto || photoState.HasDefaultPhoto ? $"/games/cover/{Id}" : null;
        confirmPhotoDelete = false;
        backgroundPreviewUrl = null;
        photoMessage = null;

        history = historyTask.Result
            .OrderByDescending(session => session.PlayedAt).ThenByDescending(session => session.Id).ToList();
        playerPhotoIds = history.Count == 0 ? [] : await PlayerPhotos.GetAvailablePlayerIdsAsync();
        var scoredPlays = history
            .SelectMany(session => session.Players
                .Where(player => player.Score.HasValue)
                .Select(player => new HighScore(session.Id, session.PlayedAt,
                    player.PlayerId, player.PlayerName, player.Score!.Value)));
        bestScore = (game.LowestScoreWins ? scoredPlays.OrderBy(result => result.Score)
                : scoredPlays.OrderByDescending(result => result.Score))
            .ThenBy(result => result.PlayedAt)
            .ThenBy(result => result.SessionId)
            .FirstOrDefault();
        expansions = expansionsTask.Result;
        expansionPhotoIds = expansions.Count > 0 ? await ExpansionPhotos.GetAvailableIdsAsync() : [];
        percentages = history.SelectMany(session => session.Players)
            .GroupBy(player => player.PlayerId)
            .Select(group => new PlayerStatistics(group.Key, group.First().PlayerName,
                group.Count(), group.Count(player => player.IsWinner),
                100d * group.Count(player => player.IsWinner) / group.Count()))
            .OrderByDescending(player => player.Wins)
            .ToList();

        trend = history
            .GroupBy(session => session.PlayedAt.ToString("yyyy-MM"))
            .OrderBy(group => group.Key)
            .Select(group => new ChartItem(group.Key, group.Count()))
            .ToList();
        participants = percentages
            .OrderByDescending(player => player.Plays)
            .Take(10)
            .Select(player => new ChartItem(player.PlayerName, player.Plays, player.PlayerId))
            .ToList();
    }

    private static string PlayerProfileHref(ChartItem item) => $"/players/{item.TargetId}";

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!focusPhotoDeleteDialog) return;
        focusPhotoDeleteDialog = false;
        await cancelPhotoDeleteButton.FocusAsync();
    }

    private void ConfirmRemovePhoto()
    {
        if (photoBusy || !photoState.HasOwnPhoto) return;
        confirmPhotoDelete = true;
        focusPhotoDeleteDialog = true;
    }

    private void CancelRemovePhoto() => confirmPhotoDelete = false;

    private void HandlePhotoDeleteKeyDown(Microsoft.AspNetCore.Components.Web.KeyboardEventArgs args)
    {
        if (args.Key == "Escape") CancelRemovePhoto();
    }

    private async Task ToggleCollection()
    {
        if (game is null || updatingCollection) return;
        updatingCollection = true;
        collectionError = null;
        try
        {
            game = game.IsOwned
                ? await Games.RemoveFromCollectionAsync(game.Id)
                : await Games.AddToCollectionAsync(game.Id);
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
            var outputType = args.File.ContentType is "image/png" or "image/webp"
                ? "image/png" : "image/jpeg";
            IBrowserFile? resized = null;
            foreach (var side in new[] { 900, 750, 600, 450 })
            {
                var candidate = await args.File.RequestImageFileAsync(outputType, side, side);
                if (candidate.Size > BoardgamePhotoService.MaxStoredBytes) continue;
                resized = candidate;
                break;
            }
            if (resized is null)
                throw new ArgumentException("De verwerkte afbeelding is te groot. Kies een kleinere foto.");
            await using var stream = resized.OpenReadStream(BoardgamePhotoService.MaxStoredBytes);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            await Photos.SetAsync(Id, buffer.ToArray());
            photoState = photoState with { HasOwnPhoto = true };
            photoUrl = $"/games/cover/{Id}?v={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
            backgroundPreviewUrl = null;
            photoMessage = "Foto opgeslagen.";
            photoError = false;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Bordspelfoto opslaan mislukt voor bordspel {BoardGameId}", Id);
            photoMessage = ex is ArgumentException ? ex.Message : "De afbeelding kon niet worden verwerkt. Probeer een andere foto.";
            photoError = true;
        }
        finally
        {
            photoBusy = false;
            photoInputVersion++;
        }
    }

    private async Task RemovePhoto()
    {
        if (photoBusy) return;
        photoBusy = true;
        photoMessage = null;
        try
        {
            await Photos.RemoveAsync(Id);
            photoState = photoState with { HasOwnPhoto = false };
            photoUrl = photoState.HasDefaultPhoto ? $"/games/cover/{Id}?v={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}" : null;
            confirmPhotoDelete = false;
            backgroundPreviewUrl = null;
            photoMessage = photoState.HasDefaultPhoto ? "Standaardafbeelding hersteld." : "Eigen afbeelding verwijderd.";
            photoError = false;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Bordspelfoto verwijderen mislukt voor bordspel {BoardGameId}", Id);
            photoMessage = "Foto verwijderen is niet gelukt.";
            photoError = true;
        }
        finally { photoBusy = false; }
    }

    private async Task PreviewBackgroundRemoval()
    {
        if (photoBusy || photoUrl is null) return;
        photoBusy = true;
        photoMessage = null;
        try
        {
            var result = await Js.InvokeAsync<BackgroundRemovalResult>("meeplePhotoBackground.remove", photoUrl);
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
            Logger.LogError(ex, "Achtergrondbewerking mislukt voor bordspel {BoardGameId}", Id);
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
            var bytes = Convert.FromBase64String(backgroundPreviewUrl[prefix.Length..]);
            await Photos.SetWithoutBackgroundAsync(Id, bytes);
            photoUrl = $"/games/cover/{Id}?v={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
            backgroundPreviewUrl = null;
            photoMessage = "Achtergrond verwijderd.";
            photoError = false;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Bewerkt bordspelbeeld opslaan mislukt voor {BoardGameId}", Id);
            photoMessage = ex is ArgumentException ? ex.Message : "De bewerkte afbeelding kon niet worden opgeslagen.";
            photoError = true;
        }
        finally { photoBusy = false; }
    }

    private sealed record BackgroundRemovalResult(string Status, string? DataUrl);
    private sealed record HighScore(int SessionId, DateOnly PlayedAt, int PlayerId, string PlayerName, int Score);
}
