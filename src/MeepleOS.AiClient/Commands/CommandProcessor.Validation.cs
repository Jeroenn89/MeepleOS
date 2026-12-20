using System.Text.Json;

namespace MeepleOS.AiClient;

public sealed partial class CommandProcessor
{
    private static void Validate(Plan plan, Catalog catalog, string command, bool readOnly)
    {
        if (plan.Actions is null || plan.Actions.Count > 20)
        {
            throw new InvalidOperationException("Ongeldig uitvoeringsplan.");
        }

        var games = catalog.Boardgames.ToList();
        var players = catalog.Players.ToList();
        var expansions = catalog.Expansions.ToList();
        foreach (var action in plan.Actions)
        {
            if (!Kinds.Contains(action.Kind))
            {
                throw new InvalidOperationException($"Onbekende actie: {action.Kind}.");
            }
            if (readOnly && !ReadKinds.Contains(action.Kind))
            {
                throw new InvalidOperationException("Alleen-lezenstand: toevoegen, wijzigen, verwijderen en potjes registreren zijn geblokkeerd.");
            }
            if (action.Kind.StartsWith("delete_") && !command.Contains("verwijder", StringComparison.OrdinalIgnoreCase) && !command.Contains("wis", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Verwijderen vereist een expliciete opdracht.");
            }
            if (action.Kind.StartsWith("update_") && !command.Contains("wijzig", StringComparison.OrdinalIgnoreCase) && !command.Contains("hernoem", StringComparison.OrdinalIgnoreCase) && !command.Contains("pas", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Wijzigen vereist een expliciete opdracht.");
            }
            ValidateAction(action, games, players, expansions);
            ValidateUpdateFields(action);
        }
    }

    private static void ValidateAction(ActionPlan a, List<Item> games, List<Item> players, List<Item> expansions)
    {
        switch (a.Kind)
        {
            case "add_player":
                RequireName(a.Name);
                if (Find(players, a.Name) is null)
                {
                    players.Add(new Item(0, a.Name!.Trim()));
                }
                break;
            case "add_boardgame":
                RequireName(a.Name);
                if (Find(games, a.Name) is null)
                {
                    ValidateNewBoardgame(a);
                    games.Add(new Item(0, a.Name!.Trim()));
                }
                break;
            case "add_to_collection":
                RequireName(a.Name);
                RequireGame(games, a.Name);
                break;
            case "add_expansion":
                RequireName(a.Name);
                RequireGame(games, a.Boardgame);
                var boardGameId = Find(games, a.Boardgame)!.Id;
                if (!expansions.Any(x => x.Name.Equals(a.Name, StringComparison.OrdinalIgnoreCase) && x.BoardGameId == boardGameId))
                {
                    expansions.Add(new Item(0, a.Name!.Trim(), boardGameId));
                }
                break;
            case "record_session":
                ValidateSessionAction(a, games, players, expansions);
                break;
            case "update_player":
            case "delete_player":
                RequireId(players, a.Id);
                break;
            case "update_boardgame":
            case "delete_boardgame":
                RequireId(games, a.Id);
                break;
            case "update_expansion":
            case "delete_expansion":
                RequireId(expansions, a.Id);
                break;
            case "update_session":
            case "delete_session":
                if (a.Id is null or < 1)
                {
                    throw new InvalidOperationException("Een bestaand potje-ID is nodig.");
                }
                break;
        }
    }

    private static void ValidateUpdateFields(ActionPlan a)
    {
        if (a.Kind.StartsWith("update_") && a.Kind != "update_player")
        {
            if (string.IsNullOrWhiteSpace(a.ChangesJson))
            {
                throw new InvalidOperationException("Wijzigingsvelden ontbreken.");
            }
            using var changes = JsonDocument.Parse(a.ChangesJson);
            if (changes.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidOperationException("Wijzigingen moeten een JSON-object zijn.");
            }
        }
        if (a.Kind == "update_player")
        {
            RequireName(a.Name);
        }
    }

    private static void ValidateNewBoardgame(ActionPlan action)
    {
        if (action.MinPlayers is null or < 1)
        {
            throw new InvalidOperationException($"Wat is het minimumaantal spelers voor {action.Name}?");
        }
        if (!action.NoMaximum && action.MaxPlayers is null)
        {
            throw new InvalidOperationException($"Wat is het maximumaantal spelers voor {action.Name} (of is er geen vast maximum)?");
        }
        if (action.MaxPlayers.HasValue && action.MaxPlayers < action.MinPlayers)
        {
            throw new InvalidOperationException($"Wat is het juiste maximumaantal spelers voor {action.Name}?");
        }
        if (action.EstimatedMinutes is null or < 1)
        {
            throw new InvalidOperationException($"Wat is de geschatte speelduur van {action.Name} in minuten?");
        }
    }

    private static void ValidateSessionAction(ActionPlan action, List<Item> games, List<Item> players,
        List<Item> expansions)
    {
        RequireGame(games, action.Boardgame);
        if (!DateOnly.TryParseExact(action.PlayedAt, "yyyy-MM-dd", out _))
        {
            throw new InvalidOperationException("Geef de speeldatum op (YYYY-MM-DD).");
        }
        if (action.Players.Count == 0 || action.Winners.Count == 0)
        {
            throw new InvalidOperationException("Voor een potje zijn deelnemers en winnaar(s) nodig.");
        }

        var names = action.Players.Select(player => player.Name.Trim()).ToList();
        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
        {
            throw new InvalidOperationException("Een deelnemer staat dubbel in het plan.");
        }
        foreach (var player in action.Players)
        {
            if (Find(players, player.Name) is null)
            {
                throw new InvalidOperationException($"Speler {player.Name} is onbekend.");
            }
        }
        foreach (var winner in action.Winners)
        {
            if (!names.Contains(winner.Trim(), StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Winnaar {winner} is geen deelnemer.");
            }
        }
        if (action.Winners.Distinct(StringComparer.OrdinalIgnoreCase).Count() != action.Winners.Count)
        {
            throw new InvalidOperationException("Een winnaar staat dubbel in het plan.");
        }

        var boardGameId = Find(games, action.Boardgame)!.Id;
        foreach (var expansionName in action.Expansions)
        {
            if (!expansions.Any(expansion => expansion.Name.Equals(expansionName, StringComparison.OrdinalIgnoreCase)
                && expansion.BoardGameId == boardGameId))
            {
                throw new InvalidOperationException($"Uitbreiding {expansionName} hoort niet bij {action.Boardgame}.");
            }
        }
    }

    private static void RequireName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
        {
            throw new InvalidOperationException("Een geldige naam ontbreekt.");
        }
    }
    private static void RequireGame(List<Item> games, string? name)
    {
        if (Find(games, name) is null)
        {
            throw new InvalidOperationException($"Bordspel {name ?? "(onbekend)"} is onbekend.");
        }
    }
    private static void RequireId(List<Item> items, int? id)
    {
        if (id is null or < 1 || !items.Any(item => item.Id == id))
        {
            throw new InvalidOperationException($"ID {id} bestaat niet in de huidige catalogus.");
        }
    }

}
