using System.Text.Json;

namespace MeepleOS.BusinessLayer.Services;

public sealed partial class GameSessionService
{
    private static int ReadInt(JsonElement value, string field) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var result)
            ? result : throw new ArgumentException($"{field} moet een geheel getal zijn.");

    private static int? ReadNullableInt(JsonElement value, string field) =>
        value.ValueKind == JsonValueKind.Null ? null : ReadInt(value, field);

    private static List<int> ReadIds(JsonElement value, string field)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new ArgumentException($"{field} moet een lijst zijn.");
        }

        return value.EnumerateArray().Select(x => ReadInt(x, field)).ToList();
    }

    private async Task ValidateAsync(int boardGameId, DateOnly playedAt,
        IReadOnlyList<SessionPlayerInput> players, IReadOnlyCollection<int> winnerPlayerIds,
        IReadOnlyCollection<int> expansionIds)
    {
        if (boardGameId < 1)
        {
            throw new ArgumentException("Selecteer een geldig bordspel.", nameof(boardGameId));
        }

        if (playedAt == default)
        {
            throw new ArgumentException("Geef een geldige speeldatum op.", nameof(playedAt));
        }

        if (players is null || players.Count == 0)
        {
            throw new ArgumentException("Een potje moet minstens één deelnemer hebben.", nameof(players));
        }

        if (winnerPlayerIds is null || winnerPlayerIds.Count == 0)
        {
            throw new ArgumentException("Selecteer minstens één winnaar.", nameof(winnerPlayerIds));
        }

        var playerIds = new HashSet<int>();
        foreach (var player in players)
        {
            if (player is null || player.PlayerId < 1)
            {
                throw new ArgumentException("Alle deelnemers moeten een geldig speler-ID hebben.", nameof(players));
            }

            if (!playerIds.Add(player.PlayerId))
            {
                throw new ArgumentException("Een speler mag maar één keer aan hetzelfde potje deelnemen.", nameof(players));
            }

            if (player.Position is < 1)
            {
                throw new ArgumentException("Een eindpositie moet minimaal 1 zijn.", nameof(players));
            }
        }

        var winners = new HashSet<int>();
        foreach (var winnerId in winnerPlayerIds)
        {
            if (!winners.Add(winnerId))
            {
                throw new ArgumentException("Een winnaar mag maar één keer opgegeven worden.", nameof(winnerPlayerIds));
            }

            if (!playerIds.Contains(winnerId))
            {
                throw new ArgumentException("Iedere winnaar moet aan het potje deelnemen.", nameof(winnerPlayerIds));
            }
        }

        if (!await sessions.BoardgameExistsAsync(boardGameId))
        {
            throw new ArgumentException("Het bordspel bestaat niet.", nameof(boardGameId));
        }

        var existingPlayerIds = await sessions.GetExistingPlayerIdsAsync(playerIds);
        if (!playerIds.IsSubsetOf(existingPlayerIds))
        {
            throw new ArgumentException("Een of meer deelnemers bestaan niet.", nameof(players));
        }

        var uniqueExpansionIds = new HashSet<int>();
        foreach (var expansionId in expansionIds)
        {
            if (expansionId < 1 || !uniqueExpansionIds.Add(expansionId))
            {
                throw new ArgumentException("Geef iedere geldige uitbreiding maximaal eenmaal op.", nameof(expansionIds));
            }
        }
        if (uniqueExpansionIds.Count > 0)
        {
            var existing = await sessions.GetExistingExpansionIdsAsync(boardGameId, uniqueExpansionIds);
            if (!uniqueExpansionIds.IsSubsetOf(existing))
            {
                throw new ArgumentException("Een of meer uitbreidingen bestaan niet of horen niet bij dit bordspel.", nameof(expansionIds));
            }
        }

    }

}
