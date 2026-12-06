using MeepleOS.BusinessLayer.Services;
using MeepleOS.Web.Services;
using Microsoft.AspNetCore.Components;

namespace MeepleOS.Web.Components.Pages;

public partial class PlayerProfile
{
    [Parameter] public int Id { get; set; }

    private PlayerResult? player;
    private List<GameSessionResult> history = [];
    private List<GameSessionResult> scoredSessions = [];
    private List<ChartItem> gameBars = [];
    private List<RivalryResult> rivalries = [];
    private string rivalSearch = "";
    private int wins;
    private double percentage;

    private static string RivalrySessionsLink(int playerId, int rivalPlayerId) =>
        $"/sessions?playerId={playerId}&withPlayerId={rivalPlayerId}";

    private List<RivalryResult> VisibleRivalries => string.IsNullOrWhiteSpace(rivalSearch)
        ? rivalries.Take(5).ToList()
        : rivalries.Where(rival => rival.RivalPlayerName.Contains(rivalSearch.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();

    protected override async Task OnParametersSetAsync()
    {
        player = (await Players.GetAllAsync()).FirstOrDefault(player => player.Id == Id);
        if (player is null)
            return;

        history = (await Sessions.GetAllAsync(playerId: Id))
            .OrderByDescending(session => session.PlayedAt).ThenByDescending(session => session.Id).ToList();
        rivalries = RivalryCalculator.Calculate(Id, history);
        rivalSearch = "";
        scoredSessions = history.Where(session => session.Players.Any(participant => participant.PlayerId == Id && participant.Score.HasValue)).ToList();
        var statistics = (await Stats.GetPlayerStatisticsAsync(playerId: Id)).Single();
        wins = statistics.Wins;
        percentage = statistics.WinPercentage;

        gameBars = history
            .GroupBy(session => session.BoardGameName)
            .OrderByDescending(group => group.Count())
            .Take(10)
            .Select(group => new ChartItem(group.Key, group.Count()))
            .ToList();
    }
}
