using MeepleOS.BusinessLayer.Services;
using System.Globalization;

namespace MeepleOS.Web.Components.Pages;

public partial class Sessions
{
    private List<GameSessionResult>? history;
    private List<PlayedGame> games = [];
    private List<PlayerResult> players = [];
    private int gameId;
    private int playerId;
    private bool onlyWithNotes;
    private static readonly CultureInfo DutchCulture = CultureInfo.GetCultureInfo("nl-NL");

    private void ResetFilters()
    {
        gameId = 0;
        playerId = 0;
        onlyWithNotes = false;
    }

    private List<GameSessionResult> VisibleSessions => history?
        .Where(MatchesFilters)
        .OrderByDescending(session => session.PlayedAt)
        .ThenByDescending(session => session.Id)
        .ToList() ?? [];

    protected override async Task OnInitializedAsync()
    {
        history = await SessionService.GetAllAsync();
        games = history.GroupBy(session => session.BoardGameId)
            .Select(group => new PlayedGame(group.Key, group.First().BoardGameName))
            .OrderBy(game => game.Name, StringComparer.Create(DutchCulture, ignoreCase: true))
            .ToList();
        players = await PlayerService.GetAllAsync();
    }

    private bool MatchesFilters(GameSessionResult session) =>
        (gameId == 0 || session.BoardGameId == gameId)
        && (playerId == 0 || session.Players.Any(player => player.PlayerId == playerId))
        && (!onlyWithNotes || !string.IsNullOrWhiteSpace(session.Notes));

    private sealed record PlayedGame(int Id, string Name);
}
