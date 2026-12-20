using System.Globalization;
using System.Text.Json;

namespace MeepleOS.BusinessLayer.Services;

public sealed partial class GameSessionService
{
    public async Task<GameSessionResult> UpdateAsync(int id, JsonElement changes)
    {
        if (id < 1)
        {
            throw new ArgumentException("Geef een geldig potje-ID op.", nameof(id));
        }

        var current = await sessions.GetByIdAsync(id)
            ?? throw new ArgumentException("Het potje bestaat niet.", nameof(id));

        if (changes.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException("Geef wijzigingen als object op.", nameof(changes));
        }

        var boardGameId = current.BoardGameId;
        var playedAt = current.PlayedAt;
        var notes = current.Notes;
        var players = current.Players.Select(x => new SessionPlayerInput(x.PlayerId, x.Score, x.Position)).ToList();
        var winners = current.Players.Where(x => x.IsWinner).Select(x => x.PlayerId).ToList();
        var expansionIds = current.Expansions.Select(x => x.Id).ToList();
        var hasPlayers = changes.TryGetProperty("players", out _);
        var hasPlayerChanges = changes.TryGetProperty("playerChanges", out _);
        var hasExpansions = changes.TryGetProperty("expansionIds", out _);
        if (hasExpansions && (changes.TryGetProperty("expansionIdsToAdd", out _) ||
            changes.TryGetProperty("expansionIdsToRemove", out _)))
        {
            throw new ArgumentException("Gebruik expansionIds of expansionIdsToAdd/expansionIdsToRemove.", nameof(changes));
        }

        if (hasPlayers && hasPlayerChanges)
        {
            throw new ArgumentException("Gebruik players of playerChanges, niet allebei.", nameof(changes));
        }

        foreach (var property in changes.EnumerateObject())
        {
            switch (property.Name)
            {
                case "boardGameId":
                    boardGameId = ReadInt(property.Value, property.Name);
                    break;
                case "playedAt":
                    playedAt = ReadPlayedAt(property.Value);
                    break;

                case "notes":
                    notes = ReadNotes(property.Value);
                    break;

                case "players":
                    players = ReadPlayers(property.Value);
                    break;

                case "winnerPlayerIds":
                    if (property.Value.ValueKind != JsonValueKind.Array)
                    {
                        throw new ArgumentException("Geef winnaars als lijst op.", nameof(changes));
                    }
                    winners = property.Value.EnumerateArray().Select(x => ReadInt(x, "winnerPlayerIds")).ToList();
                    break;

                case "expansionIds":
                    expansionIds = ReadIds(property.Value, "expansionIds");
                    break;

                case "expansionIdsToAdd":
                    foreach (var expansionId in ReadIds(property.Value, "expansionIdsToAdd"))
                    {
                        if (expansionIds.Contains(expansionId))
                        {
                            throw new ArgumentException("De uitbreiding is al aan dit potje gekoppeld.", nameof(changes));
                        }
                        expansionIds.Add(expansionId);
                    }
                    break;

                case "expansionIdsToRemove":
                    foreach (var expansionId in ReadIds(property.Value, "expansionIdsToRemove"))
                    {
                        if (!expansionIds.Remove(expansionId))
                        {
                            throw new ArgumentException("De uitbreiding is niet aan dit potje gekoppeld.", nameof(changes));
                        }
                    }
                    break;

                case "playerChanges":
                    ApplyPlayerChanges(property.Value, players);
                    break;
                default:
                    throw new ArgumentException($"Onbekend wijzigingsveld: {property.Name}.", nameof(changes));
            }
        }

        await ValidateAsync(boardGameId, playedAt, players, winners, expansionIds);
        notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

        return await sessions.UpdateAsync(id, boardGameId, playedAt, notes, players, winners.ToHashSet(), expansionIds)
            ?? throw new ArgumentException("Het potje bestaat niet meer.", nameof(id));
    }

    private static DateOnly ReadPlayedAt(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String ||
            !DateOnly.TryParseExact(value.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var playedAt))
        {
            throw new ArgumentException("Geef een speeldatum als YYYY-MM-DD op.", "changes");
        }

        return playedAt;
    }

    private static string? ReadNotes(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.String => value.GetString(),
            _ => throw new ArgumentException("Opmerkingen moeten tekst of null zijn.", "changes")
        };
    }

    private static List<SessionPlayerInput> ReadPlayers(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new ArgumentException("Geef deelnemers als lijst op.", "changes");
        }

        try
        {
            return JsonSerializer.Deserialize<List<SessionPlayerInput>>(value.GetRawText(),
                new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
        }
        catch (JsonException ex)
        {
            throw new ArgumentException("De deelnemerslijst is ongeldig.", "changes", ex);
        }
    }

    private static void ApplyPlayerChanges(JsonElement value, List<SessionPlayerInput> players)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new ArgumentException("Geef spelerwijzigingen als lijst op.", "changes");
        }

        var changedIds = new HashSet<int>();
        foreach (var change in value.EnumerateArray())
        {
            if (change.ValueKind != JsonValueKind.Object || !change.TryGetProperty("playerId", out var playerIdValue))
            {
                throw new ArgumentException("Elke spelerwijziging vereist een playerId.", "changes");
            }

            var playerId = ReadInt(playerIdValue, "playerId");
            if (!changedIds.Add(playerId))
            {
                throw new ArgumentException("Een deelnemer mag maar eenmaal worden gewijzigd.", "changes");
            }

            var index = players.FindIndex(player => player.PlayerId == playerId);
            if (index < 0)
            {
                throw new ArgumentException("De gewijzigde speler neemt niet deel aan dit potje.", "changes");
            }

            var score = players[index].Score;
            var position = players[index].Position;
            foreach (var field in change.EnumerateObject())
            {
                switch (field.Name)
                {
                    case "score":
                        score = ReadNullableInt(field.Value, "score");
                        break;
                    case "position":
                        position = ReadNullableInt(field.Value, "position");
                        break;
                    case "playerId":
                        break;
                    default:
                        throw new ArgumentException($"Onbekend spelerveld: {field.Name}.", "changes");
                }
            }

            players[index] = new SessionPlayerInput(playerId, score, position);
        }
    }
}
