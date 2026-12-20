namespace MeepleOS.AiClient;

public sealed partial class CommandProcessor
{
    private async Task<string> RecordSessionActionAsync(ActionPlan a, Catalog catalog, CancellationToken ct)
    {
        var boardgame = Find(catalog.Boardgames, a.Boardgame)!;
        var date = DateOnly.ParseExact(a.PlayedAt!, "yyyy-MM-dd");
        var participants = a.Players.Select(player => new
        {
            playerId = Find(catalog.Players, player.Name)!.Id,
            score = player.Score,
            position = player.Position
        }).ToList();
        var winners = a.Winners.Select(w => Find(catalog.Players, w)!.Id).ToList();
        var expansionIds = a.Expansions.Select(expansionName => catalog.Expansions.Single(expansion =>
            expansion.BoardGameId == boardgame.Id && expansion.Name.Equals(expansionName, StringComparison.OrdinalIgnoreCase)).Id).ToList();
        var sessions = await tools.CallAsync("get_game_sessions",
            new { boardGameId = boardgame.Id, from = a.PlayedAt, to = a.PlayedAt }, ct);
        foreach (var session in sessions.EnumerateArray())
        {
            var existingIds = session.GetProperty("players").EnumerateArray()
                .Select(player => player.GetProperty("playerId").GetInt32()).Order().ToArray();
            if (existingIds.SequenceEqual(participants.Select(x => x.playerId).Order()))
            {
                return $"Potje {boardgame.Name} op {a.PlayedAt} met deze deelnemers bestaat al; niets dubbel geregistreerd.";
            }
        }
        await tools.CallAsync("record_game_session", new
        {
            boardGameId = boardgame.Id,
            playedAt = a.PlayedAt,
            players = participants,
            winnerPlayerIds = winners,
            expansionIds,
            notes = a.Notes
        }, ct);
        return $"Potje {boardgame.Name} geregistreerd: {string.Join(", ", a.Players.Select(p => p.Name))}. Winnaar(s): {string.Join(", ", a.Winners)}.";
    }
}
