using System.Globalization;
using MeepleOS.BusinessLayer.Services;
using MeepleOS.Web.Services;
using Microsoft.AspNetCore.Components;

namespace MeepleOS.Web.Components.Pages;

public partial class Statistics
{
    [Parameter, SupplyParameterFromQuery(Name = "gameId")]
    public int? SelectedGameId { get; set; }

    [Parameter, SupplyParameterFromQuery(Name = "playerId")]
    public int? SelectedPlayerId { get; set; }

    [Parameter, SupplyParameterFromQuery(Name = "period")]
    public string? SelectedPeriod { get; set; }

    [Parameter, SupplyParameterFromQuery(Name = "year")]
    public int? SelectedYear { get; set; }

    [Parameter, SupplyParameterFromQuery(Name = "month")]
    public int? SelectedMonth { get; set; }

    private List<BoardgameResult> games = [];
    private Dictionary<int, int> minutesByGame = [];
    private List<PlayerResult> players = [];
    private FilteredStatistics? filtered;
    private List<ChartItem> timeBars = [];
    private List<ChartItem> gameBars = [];
    private List<ChartItem> winBars = [];
    private List<ChartItem> playBars = [];
    private List<ChartItem> weekdayBars = [];
    private List<LineChartPoint> linePoints = [];
    private int chartVersion;
    private List<GameSessionResult> selectedSessions = [];
    private List<GameSessionResult>? accessibleSessions;
    private (int GameId, int PlayerId, DateOnly? From, DateOnly? To)? loadedSelection;
    private List<GameSessionResult> recentSessions = [];
    private HashSet<int> gamePhotoIds = [];
    private HashSet<int> playerPhotoIds = [];
    private bool photoAvailabilityLoaded;
    private static readonly CultureInfo Dutch = CultureInfo.GetCultureInfo("nl-NL");

    private string period = "all";
    private string groupBy = "month";
    private int year = DateTime.Now.Year;
    private int month = DateTime.Now.Month;
    private int week = ISOWeek.GetWeekOfYear(DateTime.Now);
    private int gameId;
    private int playerId;
    private PlayDurationCategory durationCategory;
    private DateTime? from;
    private DateTime? to;
    private string? error;
    private string periodDescription = "Alle tijd";
    private string rankingSort = "wins";

    private string PeriodDescription => periodDescription;
    private int DistinctGames => selectedSessions.Select(session => session.BoardGameId).Distinct().Count();
    private int ActivePlayers => selectedSessions.SelectMany(session => session.Players).Select(player => player.PlayerId).Distinct().Count();
    private double AveragePlayers => selectedSessions.Count == 0 ? 0 : selectedSessions.Average(session => session.Players.Count);
    private double EstimatedHours => selectedSessions.Sum(session => (long)minutesByGame.GetValueOrDefault(session.BoardGameId)) / 60.0;
    private PopularBoardgame? TopGame => filtered?.MostPlayedBoardgames.FirstOrDefault();
    private PlayerStatistics? TopWinner => filtered?.Players.FirstOrDefault();
    private IOrderedEnumerable<PlayerStatistics> RankedPlayers => rankingSort switch
    {
        "percentage" => filtered!.Players.OrderByDescending(player => player.WinPercentage).ThenByDescending(player => player.Wins).ThenBy(player => player.PlayerName),
        "plays" => filtered!.Players.OrderByDescending(player => player.Plays).ThenByDescending(player => player.Wins).ThenBy(player => player.PlayerName),
        _ => filtered!.Players.OrderByDescending(player => player.Wins).ThenByDescending(player => player.WinPercentage).ThenBy(player => player.PlayerName)
    };
    private IGrouping<DayOfWeek, GameSessionResult>? BusiestDay => selectedSessions
        .GroupBy(session => session.PlayedAt.DayOfWeek)
        .OrderByDescending(group => group.Count())
        .ThenBy(group => ((int)group.Key + 6) % 7)
        .FirstOrDefault();
    private string BusiestDayLabel => BusiestDay is { } day ? Dutch.DateTimeFormat.GetDayName(day.Key) : "—";
    private int BusiestDayCount => BusiestDay?.Count() ?? 0;
    private static string GameProfileHref(ChartItem item) => $"/games/{item.TargetId}";
    private static string PlayerProfileHref(ChartItem item) => $"/players/{item.TargetId}";

    protected override async Task OnInitializedAsync()
    {
        if (SelectedYear is >= 1 and <= 9999)
        {
            year = SelectedYear.Value;
        }

        if (SelectedMonth is >= 1 and <= 12)
        {
            month = SelectedMonth.Value;
        }

        if (SelectedPeriod is "month" or "year")
        {
            period = SelectedPeriod;
        }

        games = await Games.GetAllAsync();
        if (SelectedGameId is int selectedId && games.Any(game => game.Id == selectedId))
        {
            gameId = selectedId;
        }

        minutesByGame = games.ToDictionary(game => game.Id, game => game.EstimatedMinutes);
        players = await Players.GetAllAsync();
        if (SelectedPlayerId is int selectedPlayerId && players.Any(player => player.Id == selectedPlayerId))
        {
            playerId = selectedPlayerId;
        }

        await Apply();
    }

    private async Task OnDurationChanged(PlayDurationCategory category)
    {
        durationCategory = category;
        await ApplyCore(reload: false);
    }

    private Task Apply() => ApplyCore(reload: true);

    private async Task ApplyCore(bool reload)
    {
        try
        {
            error = null;
            var selectedPeriod = period switch
            {
                "week" => StatisticsPeriod.Create(year: year, week: week),
                "month" => StatisticsPeriod.Create(year: year, month: month),
                "year" => StatisticsPeriod.Create(year: year),
                "custom" => StatisticsPeriod.Create(
                    from: from.HasValue ? DateOnly.FromDateTime(from.Value) : null,
                    to: to.HasValue ? DateOnly.FromDateTime(to.Value) : null),
                _ => StatisticsPeriod.Create()
            };

            var selection = (gameId, playerId, selectedPeriod.From, selectedPeriod.To);
            if (reload || accessibleSessions is null || loadedSelection != selection)
            {
                accessibleSessions = await Sessions.GetAllAsync(
                    gameId == 0 ? null : gameId,
                    playerId == 0 ? null : playerId,
                    selectedPeriod.From,
                    selectedPeriod.To);
                loadedSelection = selection;
            }
            selectedSessions = PlayDurationFilter.Apply(accessibleSessions, minutesByGame, durationCategory);
            if (!photoAvailabilityLoaded && selectedSessions.Count > 0)
            {
                var gamePhotosTask = GamePhotos.GetAvailableEffectiveGameIdsAsync();
                var playerPhotosTask = PlayerPhotos.GetAvailablePlayerIdsAsync();
                await Task.WhenAll(gamePhotosTask, playerPhotosTask);
                gamePhotoIds = gamePhotosTask.Result;
                playerPhotoIds = playerPhotosTask.Result;
                photoAvailabilityLoaded = true;
            }
            filtered = StatisticsService.CalculateFilteredStatistics(
                selectedSessions, players, playerId == 0 ? null : playerId, groupBy);
            linePoints = selectedSessions.GroupBy(session => session.PlayedAt)
                .OrderBy(group => group.Key)
                .Select(group => new LineChartPoint(group.Key, group.Count())).ToList();
            chartVersion++;
            recentSessions = selectedSessions.OrderByDescending(session => session.PlayedAt)
                .ThenByDescending(session => session.Id).Take(5).ToList();
            periodDescription = selectedPeriod.From is null && selectedPeriod.To is null
                ? "Alle tijd"
                : $"{selectedPeriod.From?.ToString("dd MMM yyyy", Dutch) ?? "Begin"} – {selectedPeriod.To?.ToString("dd MMM yyyy", Dutch) ?? "nu"}";

            timeBars = filtered.PlaysByPeriod
                .Select(count => new ChartItem(count.Period, count.Plays))
                .ToList();
            gameBars = filtered.MostPlayedBoardgames
                .Take(10)
                .Select(game => new ChartItem(game.BoardGameName, game.Plays, game.BoardGameId))
                .ToList();
            winBars = filtered.Players
                .Where(player => player.Wins > 0)
                .Take(10)
                .Select(player => new ChartItem(player.PlayerName, player.Wins, player.PlayerId))
                .ToList();
            playBars = filtered.Players.OrderByDescending(player => player.Plays)
                .ThenBy(player => player.PlayerName).Take(10)
                .Select(player => new ChartItem(player.PlayerName, player.Plays, player.PlayerId)).ToList();
            weekdayBars = Enumerable.Range(0, 7)
                .Select(index => (DayOfWeek)((index + 1) % 7))
                .Select(day => new ChartItem(Dutch.DateTimeFormat.GetDayName(day),
                    selectedSessions.Count(session => session.PlayedAt.DayOfWeek == day)))
                .ToList();
        }
        catch (Exception exception)
        {
            error = exception.Message;
            filtered = null;
        }
    }

    private async Task ResetFilters()
    {
        period = "all";
        groupBy = "month";
        year = DateTime.Now.Year;
        month = DateTime.Now.Month;
        week = ISOWeek.GetWeekOfYear(DateTime.Now);
        gameId = 0;
        playerId = 0;
        durationCategory = PlayDurationCategory.All;
        from = null;
        to = null;
        rankingSort = "wins";
        Navigation.NavigateTo("/statistics", replace: true);
        await Apply();
    }
}
