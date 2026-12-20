using MeepleOS.BusinessLayer.Services;
using MeepleOS.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

namespace MeepleOS.Web.Components.Pages;

public partial class PlayerProfile
{
    [Parameter] public int Id { get; set; }

    private PlayerResult? player;
    private string? photoUrl;
    private HashSet<int> photoIds = [];
    private HashSet<int> gamePhotoIds = [];
    private string? photoMessage;
    private bool photoError;
    private bool photoBusy;
    private int photoInputVersion;

    [Inject] private IJSRuntime JS { get; set; } = null!;
    [Inject] private ILogger<PlayerProfile> Logger { get; set; } = null!;
    private List<GameSessionResult> history = [];
    private List<GameSessionResult> allHistory = [];
    private Dictionary<int, int> minutesByGame = [];
    private PlayDurationCategory durationCategory;
    private List<GameSessionResult> scoredSessions = [];
    private List<ChartItem> gameBars = [];
    private List<RivalryResult> rivalries = [];
    private string rivalSearch = "";
    private int wins;
    private double percentage;

    private string RivalrySessionsLink(int playerId, int rivalPlayerId) =>
        $"/sessions?playerId={playerId}&withPlayerId={rivalPlayerId}&duration={durationCategory}";

    private List<RivalryResult> VisibleRivalries => string.IsNullOrWhiteSpace(rivalSearch)
        ? rivalries.Take(5).ToList()
        : rivalries.Where(rival => rival.RivalPlayerName.Contains(rivalSearch.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();

    protected override async Task OnParametersSetAsync()
    {
        player = await Players.GetByIdAsync(Id);
        if (player is null)
        {
            return;
        }

        photoIds = await Photos.GetAvailablePlayerIdsAsync();
        photoUrl = photoIds.Contains(Id) ? $"/players/photo/{Id}" : null;
        photoMessage = null;

        allHistory = (await Sessions.GetAllAsync(playerId: Id))
            .OrderByDescending(session => session.PlayedAt).ThenByDescending(session => session.Id).ToList();
        minutesByGame = (await Games.GetAllAsync()).ToDictionary(game => game.Id, game => game.EstimatedMinutes);
        gamePhotoIds = allHistory.Count == 0 ? [] : await GamePhotos.GetAvailableEffectiveGameIdsAsync();
        Recalculate();
    }

    [Inject] private BoardgameService Games { get; set; } = null!;
    private void OnDurationChanged(PlayDurationCategory category)
    {
        durationCategory = category;
        Recalculate();
    }

    private void Recalculate()
    {
        history = PlayDurationFilter.Apply(allHistory, minutesByGame, durationCategory);
        rivalries = RivalryCalculator.Calculate(Id, history);
        rivalSearch = "";
        scoredSessions = history.Where(session => session.Players.Any(participant => participant.PlayerId == Id && participant.Score.HasValue)).ToList();
        wins = history.Count(session => session.Players.Any(participant => participant.PlayerId == Id && participant.IsWinner));
        percentage = history.Count == 0 ? 0 : wins * 100.0 / history.Count;

        gameBars = history
            .GroupBy(session => new { session.BoardGameId, session.BoardGameName })
            .OrderByDescending(group => group.Count())
            .Take(10)
            .Select(group => new ChartItem(group.Key.BoardGameName, group.Count(), group.Key.BoardGameId))
            .ToList();
    }

    private static string GameProfileHref(ChartItem item) => $"/games/{item.TargetId}";

    private async Task UploadPhoto(InputFileChangeEventArgs args)
    {
        if (photoBusy)
        {
            return;
        }

        photoBusy = true;
        photoMessage = null;
        var stage = "crop";
        try
        {
            var crop = await JS.InvokeAsync<string?>("meeplePhotoCrop.edit", "player-photo-upload");
            if (crop is null)
            {
                return;
            }

            stage = "save";
            await Photos.SetAsync(Id, Convert.FromBase64String(crop));
            stage = "reload";
            photoUrl = $"/players/photo/{Id}?v={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
            photoIds.Add(Id);
            photoMessage = "Profielfoto opgeslagen.";
            photoError = false;
        }
        catch (JSException ex)
        {
            Logger.LogError(ex, "Profielfoto verwerken mislukt bij {Stage} voor speler {PlayerId}", stage, Id);
            photoMessage = ex.Message.Contains("maximaal 25 MB", StringComparison.Ordinal)
                ? "Kies een afbeelding van maximaal 25 MB."
                : ex.Message.Contains("kon niet worden geopend", StringComparison.Ordinal)
                    ? "De afbeelding kon niet worden geopend."
                    : "De afbeelding kon niet worden verwerkt. Probeer een andere foto.";
            photoError = true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or FormatException)
        {
            Logger.LogError(ex, "Profielfoto verwerken mislukt bij {Stage} voor speler {PlayerId}", stage, Id);
            photoMessage = ex.Message;
            photoError = true;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Profielfoto verwerken mislukt bij {Stage} voor speler {PlayerId}", stage, Id);
            photoMessage = "Profielfoto opslaan is niet gelukt.";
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
        if (photoBusy)
        {
            return;
        }

        photoBusy = true;
        photoMessage = null;
        try
        {
            await Photos.RemoveAsync(Id);
            photoUrl = null;
            photoIds.Remove(Id);
            photoMessage = "Profielfoto verwijderd.";
            photoError = false;
        }
        catch (InvalidOperationException ex)
        {
            photoMessage = ex.Message;
            photoError = true;
        }
        finally { photoBusy = false; }
    }
}
