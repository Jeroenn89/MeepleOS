using MeepleOS.BusinessLayer.Services;
using MeepleOS.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace MeepleOS.Web.Components.Pages;

public partial class GameProfile
{
    [Parameter] public int Id { get; set; }

    private BoardgameResult? game;
    private string? photoUrl;
    private string? photoMessage;
    private bool photoError;
    private bool photoBusy;
    private int photoInputVersion;
    [Inject] private ILogger<GameProfile> Logger { get; set; } = null!;
    private bool updatingCollection;
    private string? collectionError;
    private List<GameSessionResult> history = [];
    private List<GameExpansionResult> expansions = [];
    private List<PlayerStatistics> percentages = [];
    private List<ChartItem> trend = [];
    private List<ChartItem> participants = [];
    private List<ChartItem> winners = [];
    private HighScore? bestScore;

    protected override async Task OnParametersSetAsync()
    {
        game = (await Games.GetAllAsync()).FirstOrDefault(game => game.Id == Id);
        if (game is null)
            return;

        photoUrl = await Photos.GetAsync(Id);
        photoMessage = null;

        history = (await Sessions.GetAllAsync(boardGameId: Id))
            .OrderByDescending(session => session.PlayedAt).ThenByDescending(session => session.Id).ToList();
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
        expansions = await Expansions.GetAllAsync(Id);
        percentages = (await Stats.GetPlayerStatisticsAsync(boardGameId: Id))
            .Where(player => player.Plays > 0)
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
            .Select(player => new ChartItem(player.PlayerName, player.Plays))
            .ToList();
        winners = percentages
            .Where(player => player.Wins > 0)
            .Take(10)
            .Select(player => new ChartItem(player.PlayerName, player.Wins))
            .ToList();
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
            var resized = await args.File.RequestImageFileAsync("image/jpeg", 900, 900);
            await using var stream = resized.OpenReadStream(BoardgamePhotoService.MaxStoredBytes);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            await Photos.SetAsync(Id, buffer.ToArray());
            photoUrl = await Photos.GetAsync(Id);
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
            photoUrl = null;
            photoMessage = "Foto verwijderd.";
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

    private sealed record HighScore(int SessionId, DateOnly PlayedAt, int PlayerId, string PlayerName, int Score);
}
