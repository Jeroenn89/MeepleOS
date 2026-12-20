using MeepleOS.BusinessLayer.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace MeepleOS.Web.Components.Pages;

public partial class Games : IAsyncDisposable
{
    private const int PageSize = 24;
    private const int NextPageSize = 12;
    private List<BoardgameResult>? games;
    private HashSet<int> photoIds = [];
    private int visibleCount = PageSize;
    private ElementReference loadSentinel;
    private ElementReference backToTopButton;
    private DotNetObjectReference<Games>? scrollReference;
    [Inject] private IJSRuntime Js { get; set; } = null!;
    private Dictionary<int, int> playCounts = [];
    private Dictionary<int, string> cardDecorations = [];
    private static readonly string[] DecorationStyles =
    [
        "game-card-fold", "game-card-stain", "game-card-tape",
        "game-card-stamp", "game-card-scribble"
    ];
    private string? search;
    private int? players;
    private int? minutes;
    private bool showPlayedNotOwned = true;
    private bool onlyPlayed;
    private string viewMode = "grid";
    private bool stateRestored;
    private double restoredScrollY;

    private void ShowGrid() { viewMode = "grid"; ResetVisible(); }
    private void ShowNames() { viewMode = "names"; ResetVisible(); }
    private void ResetVisible() => visibleCount = PageSize;

    private void ResetFilters()
    {
        search = null;
        players = null;
        minutes = null;
        showPlayedNotOwned = true;
        onlyPlayed = false;
        ResetVisible();
    }

    protected override async Task OnInitializedAsync()
    {
        games = await GameService.GetAllAsync();
        photoIds = await Photos.GetAvailableEffectiveGameIdsAsync();
        cardDecorations = games.ToDictionary(game => game.Id,
            _ => Random.Shared.Next(5) == 0
                ? DecorationStyles[Random.Shared.Next(DecorationStyles.Length)]
                : "");
        playCounts = await SessionService.GetPlayCountsByBoardgameAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (games is null)
        {
            return;
        }

        if (!stateRestored)
        {
            stateRestored = true;
            var saved = await Js.InvokeAsync<CollectionState?>("meepleCollectionScroll.load");
            if (saved is not null)
            {
                search = saved.Search;
                players = saved.Players;
                minutes = saved.Minutes;
                showPlayedNotOwned = saved.ShowPlayedNotOwned;
                onlyPlayed = saved.OnlyPlayed;
                viewMode = saved.ViewMode == "names" ? "names" : "grid";
                visibleCount = Math.Max(PageSize, saved.VisibleCount);
                restoredScrollY = saved.ScrollY;
                StateHasChanged();
                return;
            }
        }
        await Js.InvokeVoidAsync("meepleCollectionScroll.save", new CollectionState
        {
            Search = search,
            Players = players,
            Minutes = minutes,
            ShowPlayedNotOwned = showPlayedNotOwned,
            OnlyPlayed = onlyPlayed,
            ViewMode = viewMode,
            VisibleCount = visibleCount
        });
        await Js.InvokeVoidAsync("meepleBackToTop.setup", backToTopButton);
        scrollReference ??= DotNetObjectReference.Create(this);
        if (games.Count(MatchesFilters) > visibleCount)
        {
            await Js.InvokeVoidAsync("meepleCollectionScroll.observe", loadSentinel, scrollReference);
        }
        else
        {
            await Js.InvokeVoidAsync("meepleCollectionScroll.disconnect");
        }

        if (restoredScrollY > 0)
        {
            await Js.InvokeVoidAsync("meepleCollectionScroll.restoreScroll", restoredScrollY);
            restoredScrollY = 0;
        }
    }

    [JSInvokable]
    public Task LoadMore() => InvokeAsync(() =>
    {
        if (games is null || games.Count(MatchesFilters) <= visibleCount)
        {
            return;
        }

        visibleCount += NextPageSize;
        StateHasChanged();
    });

    public async ValueTask DisposeAsync()
    {
        try
        {
            await Js.InvokeVoidAsync("meepleCollectionScroll.disconnect");
            await Js.InvokeVoidAsync("meepleBackToTop.disconnect", backToTopButton);
        }
        catch (JSDisconnectedException) { }
        catch (InvalidOperationException) { }
        scrollReference?.Dispose();
    }

    private bool MatchesFilters(BoardgameResult game) =>
        game.Name.Contains(search ?? "", StringComparison.OrdinalIgnoreCase)
        && (showPlayedNotOwned || game.IsOwned)
        && (!onlyPlayed || playCounts.GetValueOrDefault(game.Id) > 0)
        && (!players.HasValue ||
            game.MinPlayers <= players.Value &&
            (!game.MaxPlayers.HasValue || game.MaxPlayers >= players.Value))
        && (!minutes.HasValue || game.EstimatedMinutes <= minutes.Value);

    public sealed class CollectionState
    {
        public string? Search { get; set; }
        public int? Players { get; set; }
        public int? Minutes { get; set; }
        public bool ShowPlayedNotOwned { get; set; } = true;
        public bool OnlyPlayed { get; set; }
        public string ViewMode { get; set; } = "grid";
        public int VisibleCount { get; set; } = PageSize;
        public double ScrollY { get; set; }
    }
}
