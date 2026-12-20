using System.Text.Json;
using MeepleOS.BusinessLayer.Services;

namespace MeepleOS.Web.Components.Pages;

public partial class Manage
{
    private Task SaveGame() => Run(async () =>
    {
        if (editGameId == 0)
        {
            await GameService.AddAsync(gameName, minPlayers, maxPlayers, duration, lowestScoreWins);
        }
        else
        {
            var changes = JsonSerializer.SerializeToElement(new
            {
                name = gameName,
                minPlayers,
                maxPlayers,
                estimatedMinutes = duration,
                lowestScoreWins
            });
            await GameService.UpdateAsync(editGameId, changes);
        }
    }, editGameId == 0 ? "add_boardgame" : "update_boardgame",
        new
        {
            id = editGameId == 0 ? (int?)null : editGameId,
            name = gameName,
            minPlayers,
            maxPlayers,
            estimatedMinutes = duration,
            lowestScoreWins
        });

    private Task SaveExpansion() => Run(async () =>
    {
        if (editExpansionId == 0)
        {
            await ExpansionService.AddAsync(expansionGameId, expansionName, expansionDescription);
        }
        else
        {
            var changes = JsonSerializer.SerializeToElement(new
            {
                name = expansionName,
                description = expansionDescription
            });
            await ExpansionService.UpdateAsync(editExpansionId, changes);
        }
    }, editExpansionId == 0 ? "add_game_expansion" : "update_game_expansion",
        new
        {
            id = editExpansionId == 0 ? (int?)null : editExpansionId,
            boardGameId = expansionGameId,
            name = expansionName,
            description = expansionDescription
        });

    private Task SavePlayer() => Run(async () =>
    {
        if (editPlayerId == 0)
        {
            await PlayerService.AddAsync(playerName);
        }
        else
        {
            await PlayerService.UpdateAsync(editPlayerId, playerName);
        }
    }, editPlayerId == 0 ? "add_player" : "update_player",
        new { id = editPlayerId == 0 ? (int?)null : editPlayerId, name = playerName });

    private Task SaveSession() => Run(async () =>
    {
        var participants = rows.Select(row => new SessionPlayerInput(row.Id, row.Score, row.Position)).ToList();
        var winnerIds = rows.Where(row => row.Winner).Select(row => row.Id).ToList();
        var expansionIds = selectedExpansionIds.ToList();
        var playedAt = DateOnly.FromDateTime(sessionDate);

        if (editSessionId == 0)
        {
            await SessionService.RecordAsync(sessionGameId, playedAt, participants, winnerIds, notes, expansionIds);
        }
        else
        {
            var changes = JsonSerializer.SerializeToElement(new
            {
                boardGameId = sessionGameId,
                playedAt = playedAt.ToString("yyyy-MM-dd"),
                players = participants,
                winnerPlayerIds = winnerIds,
                notes,
                expansionIds
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            await SessionService.UpdateAsync(editSessionId, changes);
        }
    }, editSessionId == 0 ? "record_game_session" : "update_game_session",
        new
        {
            id = editSessionId == 0 ? (int?)null : editSessionId,
            boardGameId = sessionGameId,
            playedAt = DateOnly.FromDateTime(sessionDate).ToString("yyyy-MM-dd"),
            players = rows.Select(row => new { playerId = row.Id, score = row.Score, position = row.Position }).ToArray(),
            winnerPlayerIds = rows.Where(row => row.Winner).Select(row => row.Id).ToArray(),
            notes,
            expansionIds = selectedExpansionIds.ToArray()
        });

}
