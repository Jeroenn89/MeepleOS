using MeepleOS.BusinessLayer.Services;

namespace MeepleOS.Web.Components.Pages;

public partial class Manage
{
    private void LoadGame()
    {
        var game = games.FirstOrDefault(game => game.Id == editGameId);
        if (game is null)
        {
            gameName = "";
            minPlayers = 2;
            maxPlayers = 4;
            duration = 45;
            lowestScoreWins = false;
            return;
        }

        gameName = game.Name;
        minPlayers = game.MinPlayers;
        maxPlayers = game.MaxPlayers;
        duration = game.EstimatedMinutes;
        lowestScoreWins = game.LowestScoreWins;
    }

    private void LoadExpansion()
    {
        var expansion = expansions.FirstOrDefault(expansion => expansion.Id == editExpansionId);
        if (expansion is null)
        {
            expansionGameId = 0;
            expansionGameSearch = "";
            expansionName = "";
            expansionDescription = "";
            return;
        }

        expansionGameId = expansion.BoardGameId;
        expansionGameSearch = games.FirstOrDefault(game => game.Id == expansionGameId)?.Name ?? "";
        expansionName = expansion.Name;
        expansionDescription = expansion.Description ?? "";
    }

    private void LoadPlayer()
    {
        playerName = players.FirstOrDefault(player => player.Id == editPlayerId)?.Name ?? "";
    }

    private void LoadSession()
    {
        var session = sessions.FirstOrDefault(session => session.Id == editSessionId);
        if (session is null)
        {
            sessionGameId = 0;
            sessionGameSearch = "";
            sessionDate = DateTime.Today;
            notes = "";
            rows = [];
            selectedExpansionIds = [];
            addPlayerId = 0;
            return;
        }

        sessionGameId = session.BoardGameId;
        sessionGameSearch = session.BoardGameName;
        sessionDate = session.PlayedAt.ToDateTime(TimeOnly.MinValue);
        notes = session.Notes ?? "";
        selectedExpansionIds = session.Expansions.Select(expansion => expansion.Id).ToHashSet();
        rows = session.Players.Select(player => new ParticipantRow(player.PlayerId, player.PlayerName)
        {
            Winner = player.IsWinner,
            Score = player.Score,
            Position = player.Position
        }).ToList();
        addPlayerId = 0;
    }

    private void AddParticipant()
    {
        var player = players.FirstOrDefault(player => player.Id == addPlayerId);
        if (player is null || rows.Any(row => row.Id == player.Id))
        {
            return;
        }

        rows.Add(new ParticipantRow(player.Id, player.Name));
        addPlayerId = 0;
    }

    private void RemoveParticipant(int id) => rows.RemoveAll(row => row.Id == id);

    private void ToggleExpansion(int id, bool selected)
    {
        if (selected)
        {
            selectedExpansionIds.Add(id);
        }
        else
        {
            selectedExpansionIds.Remove(id);
        }
    }

}
