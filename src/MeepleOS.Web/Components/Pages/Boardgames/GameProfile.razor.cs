using MeepleOS.BusinessLayer.Services;
using MeepleOS.Web.Services;
using Microsoft.AspNetCore.Components;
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
        {
            return;
        }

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
        if (!focusPhotoDeleteDialog)
        {
            return;
        }

        focusPhotoDeleteDialog = false;
        await cancelPhotoDeleteButton.FocusAsync();
    }

    private void ConfirmRemovePhoto()
    {
        if (photoBusy || !photoState.HasOwnPhoto)
        {
            return;
        }

        confirmPhotoDelete = true;
        focusPhotoDeleteDialog = true;
    }

    private void CancelRemovePhoto() => confirmPhotoDelete = false;

    private void HandlePhotoDeleteKeyDown(Microsoft.AspNetCore.Components.Web.KeyboardEventArgs args)
    {
        if (args.Key == "Escape")
        {
            CancelRemovePhoto();
        }
    }

    private async Task ToggleCollection()
    {
        if (game is null || updatingCollection)
        {
            return;
        }

        updatingCollection = true;
        collectionError = null;
        try
        {
            game = game.IsOwned
                ? await Games.RemoveFromCollectionAsync(game.Id)
                : await Games.AddToCollectionAsync(game.Id);
        }
        catch (Exception)
        {
            collectionError = "Bijwerken van je collectie is niet gelukt.";
        }
        finally
        {
            updatingCollection = false;
        }
    }

    private sealed record HighScore(int SessionId, DateOnly PlayedAt, int PlayerId, string PlayerName, int Score);
}
