using MeepleOS.BusinessLayer.Services;
using MeepleOS.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
namespace MeepleOS.Web.Components.Pages;

public partial class Expansions
{
    private const int PageSize = 24;
    private const int NextPageSize = 12;
    private List<GameExpansionResult> expansions = [];
    private Dictionary<int, int> useCounts = [];
    private HashSet<int> photoIds = [];
    private bool loaded;
    private string? search;
    private int boardGameId;
    private bool onlyPlayed;
    private bool showNotOwned = true;
    private string viewMode = "grid";
    private int visibleCount = PageSize;
    private ElementReference loadSentinel;
    private ElementReference backToTopButton;
    private DotNetObjectReference<Expansions>? scrollReference;
    private bool stateRestored;
    private double restoredScrollY;

    private void ShowGrid() { viewMode = "grid"; ResetVisible(); }
    private void ShowNames() { viewMode = "names"; ResetVisible(); }
    private void ResetVisible() => visibleCount = PageSize;

    protected override async Task OnInitializedAsync()
    {
        expansions = await ExpansionService.GetAllAsync();
        photoIds = await Photos.GetAvailableIdsAsync();
        useCounts = await SessionService.GetUseCountsByExpansionAsync();
        loaded = true;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!loaded)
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
                boardGameId = saved.BoardGameId;
                onlyPlayed = saved.OnlyPlayed;
                showNotOwned = saved.ShowNotOwned;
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
            BoardGameId = boardGameId,
            OnlyPlayed = onlyPlayed,
            ShowNotOwned = showNotOwned,
            ViewMode = viewMode,
            VisibleCount = visibleCount
        });
        await Js.InvokeVoidAsync("meepleBackToTop.setup", backToTopButton);
        scrollReference ??= DotNetObjectReference.Create(this);
        if (expansions.Count(MatchesFilters) > visibleCount)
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
        if (expansions.Count(MatchesFilters) <= visibleCount)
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

    private void ResetFilters()
    {
        search = null;
        boardGameId = 0;
        onlyPlayed = false;
        showNotOwned = true;
        ResetVisible();
    }

    private bool MatchesFilters(GameExpansionResult expansion) =>
        expansion.Name.Contains(search ?? "", StringComparison.OrdinalIgnoreCase)
        && (boardGameId == 0 || expansion.BoardGameId == boardGameId)
        && (showNotOwned || expansion.IsOwned)
        && (!onlyPlayed || useCounts.GetValueOrDefault(expansion.Id) > 0);

    public sealed class CollectionState
    {
        public string? Search { get; set; }
        public int BoardGameId { get; set; }
        public bool OnlyPlayed { get; set; }
        public bool ShowNotOwned { get; set; } = true;
        public string ViewMode { get; set; } = "grid";
        public int VisibleCount { get; set; } = PageSize;
        public double ScrollY { get; set; }
    }
}
