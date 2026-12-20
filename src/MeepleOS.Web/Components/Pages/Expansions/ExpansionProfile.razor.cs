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
        if (expansion is null)
        {
            return;
        }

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
        if (expansion is null || updatingCollection)
        {
            return;
        }

        updatingCollection = true;
        collectionError = null;
        try
        {
            expansion = expansion.IsOwned
                ? await Expansions.RemoveFromCollectionAsync(Id)
                : await Expansions.AddToCollectionAsync(Id);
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
}
