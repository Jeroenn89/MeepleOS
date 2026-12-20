using MeepleOS.BusinessLayer.Services;
using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace MeepleOS.Web.Components.Pages;

public partial class Sessions : IAsyncDisposable
{
    private const int PageSize = 30;
    private const int NextPageSize = 20;
    [Parameter, SupplyParameterFromQuery(Name = "playerId")]
    public int? SelectedPlayerId { get; set; }

    [Parameter, SupplyParameterFromQuery(Name = "withPlayerId")]
    public int? SelectedWithPlayerId { get; set; }

    [Parameter, SupplyParameterFromQuery(Name = "duration")]
    public string? SelectedDuration { get; set; }

    private List<GameSessionResult>? history;
    private HashSet<int> boardgamePhotoIds = [];
    private HashSet<int> playerPhotoIds = [];
    private ElementReference backToTopButton;
    [Inject] private IJSRuntime Js { get; set; } = null!;
    private int visibleCount = PageSize;
    private List<PlayedGame> games = [];
    [Inject] private BoardgameService Boardgames { get; set; } = null!;
    private Dictionary<int, int> minutesByGame = [];
    private PlayDurationCategory durationCategory;
    private List<PlayerResult> players = [];
    private int gameId;
    private int playerId;
    private int withPlayerId;
    private bool onlyWithNotes;
    private DateTime? fromDate;
    private DateTime? toDate;
    private bool queryInitialized;
    private int? appliedPlayerQuery;
    private int? appliedWithPlayerQuery;
    private string? appliedDurationQuery;
    private static readonly CultureInfo DutchCulture = CultureInfo.GetCultureInfo("nl-NL");

    protected override void OnParametersSet()
    {
        if (queryInitialized && SelectedPlayerId == appliedPlayerQuery
            && SelectedWithPlayerId == appliedWithPlayerQuery
            && SelectedDuration == appliedDurationQuery)
        {
            return;
        }

        queryInitialized = true;
        ResetVisible();
        appliedPlayerQuery = SelectedPlayerId;
        appliedWithPlayerQuery = SelectedWithPlayerId;
        appliedDurationQuery = SelectedDuration;
        durationCategory = Enum.TryParse<PlayDurationCategory>(SelectedDuration, true, out var category)
            && Enum.IsDefined(category) ? category : PlayDurationCategory.All;
        playerId = SelectedPlayerId is > 0 ? SelectedPlayerId.Value : 0;
        withPlayerId = SelectedWithPlayerId is > 0 && SelectedWithPlayerId != SelectedPlayerId
            ? SelectedWithPlayerId.Value : 0;
    }

    private void OnPlayerChanged()
    {
        if (withPlayerId == playerId)
        {
            withPlayerId = 0;
        }

        ResetVisible();
    }

    private void OnWithPlayerChanged()
    {
        if (withPlayerId == playerId)
        {
            withPlayerId = 0;
        }

        ResetVisible();
    }

    private void ResetVisible() => visibleCount = PageSize;
    private void LoadMore() => visibleCount += NextPageSize;

    private void ResetFilters()
    {
        gameId = 0;
        durationCategory = PlayDurationCategory.All;
        playerId = 0;
        withPlayerId = 0;
        onlyWithNotes = false;
        fromDate = null;
        toDate = null;
        ResetVisible();
        Navigation.NavigateTo("/sessions", replace: true);
    }

    private List<GameSessionResult> VisibleSessions => history?
        .Where(MatchesFilters)
        .OrderByDescending(session => session.PlayedAt)
        .ThenByDescending(session => session.Id)
        .ToList() ?? [];

    protected override async Task OnInitializedAsync()
    {
        history = await SessionService.GetAllAsync();
        minutesByGame = (await Boardgames.GetAllAsync()).ToDictionary(game => game.Id, game => game.EstimatedMinutes);
        boardgamePhotoIds = await Photos.GetAvailableEffectiveGameIdsAsync();
        playerPhotoIds = await PlayerPhotos.GetAvailablePlayerIdsAsync();
        games = history.GroupBy(session => session.BoardGameId)
            .Select(group => new PlayedGame(group.Key, group.First().BoardGameName))
            .OrderBy(game => game.Name, StringComparer.Create(DutchCulture, ignoreCase: true))
            .ToList();
        players = await PlayerService.GetAllAsync();
        if (playerId != 0 && players.All(player => player.Id != playerId))
        {
            playerId = 0;
        }

        if (withPlayerId != 0 && players.All(player => player.Id != withPlayerId))
        {
            withPlayerId = 0;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            await Js.InvokeVoidAsync("meepleBackToTop.setup", backToTopButton);
        }
    }

    public async ValueTask DisposeAsync()
    {
        try { await Js.InvokeVoidAsync("meepleBackToTop.disconnect", backToTopButton); }
        catch (JSDisconnectedException) { }
        catch (InvalidOperationException) { }
    }

    private bool MatchesFilters(GameSessionResult session) =>
        PlayDurationFilter.Matches(minutesByGame.TryGetValue(session.BoardGameId, out var minutes) ? minutes : null, durationCategory)
        && (gameId == 0 || session.BoardGameId == gameId)
        && (playerId == 0 || session.Players.Any(player => player.PlayerId == playerId))
        && (withPlayerId == 0 || session.Players.Any(player => player.PlayerId == withPlayerId))
        && (!onlyWithNotes || !string.IsNullOrWhiteSpace(session.Notes))
        && (!fromDate.HasValue || session.PlayedAt >= DateOnly.FromDateTime(fromDate.Value))
        && (!toDate.HasValue || session.PlayedAt <= DateOnly.FromDateTime(toDate.Value));

    private sealed record PlayedGame(int Id, string Name);
}
