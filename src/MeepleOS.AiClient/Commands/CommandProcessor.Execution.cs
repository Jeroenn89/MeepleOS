using System.Text.Json;

namespace MeepleOS.AiClient;

public sealed partial class CommandProcessor
{
    private async Task<CommandResult> FinishAsync(string fullCommand, Plan plan, Catalog catalog,
        IReadOnlyList<GameSearchHit> searchHits, string? verifiedGameName, DateOnly today, int countBefore,
        List<string> completed, CancellationToken ct)
    {
        var count = (planner as IRequestCounter)?.RequestCount - countBefore ?? 1;
        if (RegistrationIntent.IsMatch(fullCommand) && plan.Actions is { Count: > 0 })
        {
            PendingActions = plan.Actions.Select(Clone).ToArray();
        }

        if (!string.IsNullOrWhiteSpace(plan.Question) && MissingFactsQuestion.IsMatch(plan.Question)
            && !PlanSafety.NeedsGameFacts(fullCommand))
        {
            if (plan.Actions is null || !plan.Actions.Any(action => action.Kind is "add_boardgame" or "record_session"))
            {
                var facts = PlanSafety.UserGameFacts(fullCommand);
                plan = await planner.PlanAsync($"{fullCommand}{Environment.NewLine}De gebruiker heeft nu alle spelgegevens opgegeven: minimaal {facts.MinPlayers} spelers, "
                    + $"{(facts.NoMaximum ? "geen vast maximum" : $"maximaal {facts.MaxPlayers} spelers")}, "
                    + $"{facts.Minutes} minuten. Maak nu het volledige plan voor de oorspronkelijke opdracht, inclusief deelnemers, winnaar en speeldatum. Vraag deze gegevens niet opnieuw.",
                    catalog, today, ct);
                MergePendingActions(plan);
                if (plan.Actions is { Count: > 0 })
                {
                    PendingActions = plan.Actions.Select(Clone).ToArray();
                }
            }
            if (plan.Actions is { Count: > 0 } && plan.Actions.Any(action => action.Kind is "add_boardgame" or "record_session"))
            {
                plan.Question = null;
            }
        }
        if (!string.IsNullOrWhiteSpace(plan.Question))
        {
            plan.Question = NormalizeGameFactQuestion(plan.Question, fullCommand);
            PendingCommand = fullCommand;
            PendingQuestion = plan.Question;
            PendingChoices = [];
            if (BoardgameQuestion.IsMatch(plan.Question) && searchHits.Count > 0)
            {
                PendingChoices = searchHits.Where(hit => TavilyGameSearch.BggId(hit).HasValue)
                    .GroupBy(TavilyGameSearch.BggId).Select(group => group.First()).ToArray();
            }

            return new CommandResult(plan.Question!, count, GameFactExample(plan.Question!, fullCommand));
        }

        if (RegistrationIntent.IsMatch(fullCommand) && plan.Actions is { Count: > 0 }
            && plan.Actions.All(action => ReadKinds.Contains(action.Kind)))
        {
            PendingCommand = fullCommand;
            PendingQuestion = "De registratie is nog niet compleet. Welke gegevens ontbreken nog?";
            return new CommandResult("De registratie is nog niet compleet. Welke gegevens ontbreken nog?", count);
        }
        if (RegistrationIntent.IsMatch(fullCommand) && plan.Actions is not null)
        {
            plan.Actions.RemoveAll(action => ReadKinds.Contains(action.Kind));
        }

        if (searchHits.Count > 0 && onTrace is not null)
        {
            foreach (var game in (plan.Actions ?? []).Where(action => action.Kind == "add_boardgame"))
            {
                TraceCandidate("minimumaantal spelers", game.MinPlayers, searchHits, onTrace);
                TraceCandidate("maximumaantal spelers", game.MaxPlayers, searchHits, onTrace);
                TraceCandidate("speelduur", game.EstimatedMinutes, searchHits, onTrace);
            }
        }

        plan = PlanSafety.Prepare(plan, catalog, fullCommand, readOnly, searchHits, onTrace, verifiedGameName);
        TraceGamePlan("Plan na broncontrole", plan, onTrace);
        Validate(plan, catalog, fullCommand, readOnly);
        PendingCommand = null;
        PendingQuestion = null;
        PendingChoices = [];
        PendingSearchName = null;
        RejectedBggIds = [];
        PendingActions = [];
        if (plan.Actions.Count > 0 && plan.Actions.All(action => ReadKinds.Contains(action.Kind)))
        {
            return new CommandResult(await ReadAnswer.AnswerAsync(fullCommand, plan.Actions, catalog, tools, ct), count);
        }

        foreach (var action in plan.Actions)
        {
            var message = await Execute(action, catalog, ct);
            if (action.Kind == "add_boardgame" && message.Contains(" toegevoegd.", StringComparison.Ordinal)
                && searchHits.Count > 0)
            {
                message += FormatOnlineFacts(action, fullCommand, searchHits);
            }

            completed.Add(message);
        }
        return new CommandResult(completed.Count == 0 ? "Geen actie nodig." : string.Join(Environment.NewLine, completed), count);
    }

    private async Task<Catalog> ReadCatalog(CancellationToken ct)
    {
        var me = await tools.CallAsync("get_my_account", ct: ct);
        var games = await tools.CallAsync("get_boardgames", ct: ct);
        var players = await tools.CallAsync("get_players", ct: ct);
        var expansions = await tools.CallAsync("get_game_expansions", ct: ct);
        static List<Item> Read(JsonElement array) => array.EnumerateArray().Select(x => new Item(
            x.GetProperty("id").GetInt32(), x.GetProperty("name").GetString()!,
            x.TryGetProperty("boardGameId", out var id) ? id.GetInt32() : null,
            !x.TryGetProperty("isOwned", out var owned) || owned.ValueKind == JsonValueKind.True,
            LowestScoreWins: x.TryGetProperty("lowestScoreWins", out var lowest) && lowest.ValueKind == JsonValueKind.True)).ToList();
        var selfName = me.TryGetProperty("playerName", out var playerName) && playerName.ValueKind == JsonValueKind.String
            ? playerName.GetString() : null;
        return new Catalog(Read(games), Read(players), Read(expansions), selfName);
    }

    private static Item? Find(List<Item> list, string? name) => list.FirstOrDefault(x =>
        string.Equals(x.Name.Trim(), name?.Trim(), StringComparison.OrdinalIgnoreCase));

    private async Task<string> Execute(ActionPlan a, Catalog catalog, CancellationToken ct)
    {
        JsonElement result;
        switch (a.Kind)
        {
            case "get_boardgames": return FormatItems("Bordspellen", catalog.Boardgames);
            case "get_players": return FormatItems("Spelers", catalog.Players);
            case "get_expansions":
                return FormatItems("Uitbreidingen", catalog.Expansions, x => $"{x.Name} ({catalog.Boardgames.FirstOrDefault(g => g.Id == x.BoardGameId)?.Name ?? "onbekend bordspel"})");
            case "add_player":
                if (Find(catalog.Players, a.Name) is { } existingPlayer)
                {
                    return $"Speler {existingPlayer.Name} bestaat al.";
                }

                result = await tools.CallAsync("add_player", new { name = a.Name!.Trim() }, ct);
                catalog.Players.Add(new Item(result.GetProperty("id").GetInt32(), result.GetProperty("name").GetString()!));
                return $"Speler {a.Name} toegevoegd.";
            case "add_boardgame":
                if (Find(catalog.Boardgames, a.Name) is { } existingGame)
                {
                    return $"Bordspel {existingGame.Name} bestaat al.";
                }

                result = await tools.CallAsync("add_boardgame", new { name = a.Name!.Trim(), minPlayers = a.MinPlayers, maxPlayers = a.NoMaximum ? null : a.MaxPlayers, estimatedMinutes = a.EstimatedMinutes }, ct);
                catalog.Boardgames.Add(new Item(result.GetProperty("id").GetInt32(), result.GetProperty("name").GetString()!));
                return $"Bordspel {a.Name} toegevoegd.";
            case "add_to_collection":
                var collectionGame = Find(catalog.Boardgames, a.Name)!;
                if (collectionGame.IsOwned)
                {
                    return $"{collectionGame.Name} staat al in je collectie.";
                }

                if (collectionGame.CatalogOnly)
                {
                    await tools.CallAsync("add_existing_boardgame_to_collection", new { name = collectionGame.Name }, ct);
                }
                else
                {
                    await tools.CallAsync("add_boardgame_to_collection", new { id = collectionGame.Id }, ct);
                }

                return $"{collectionGame.Name} aan je collectie toegevoegd.";
            case "add_expansion":
                var game = Find(catalog.Boardgames, a.Boardgame)!;
                if (catalog.Expansions.Any(x => x.BoardGameId == game.Id && x.Name.Equals(a.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    return $"Uitbreiding {a.Name} bestaat al.";
                }

                result = await tools.CallAsync("add_game_expansion", new { boardGameId = game.Id, name = a.Name!.Trim(), description = a.Description }, ct);
                catalog.Expansions.Add(new Item(result.GetProperty("id").GetInt32(), result.GetProperty("name").GetString()!, game.Id));
                return $"Uitbreiding {a.Name} aan {game.Name} toegevoegd.";
            case "record_session":
                return await RecordSessionActionAsync(a, catalog, ct);
            case "get_sessions": return await ReadAnswer.AnswerAsync("Toon potjes", [a], catalog, tools, ct);
            case "get_player_statistics":
            case "get_boardgame_statistics":
            case "get_leaderboard":
            case "get_play_statistics":
                return await ReadAnswer.AnswerAsync("Toon statistieken", [a], catalog, tools, ct);
            default:
                var tool = a.Kind.Replace("_expansion", "_game_expansion").Replace("_session", "_game_session");
                object args = a.Kind == "update_player" ? new { id = a.Id, name = a.Name } : a.Kind.StartsWith("update_") ? new { id = a.Id, changes = JsonDocument.Parse(a.ChangesJson!).RootElement } : new { id = a.Id };
                result = await tools.CallAsync(tool, args, ct);
                if (a.Kind.StartsWith("delete_") && result.ValueKind == JsonValueKind.False)
                {
                    throw new InvalidOperationException($"{tool} bevestigde de verwijdering niet.");
                }

                return $"{tool} voor ID {a.Id} uitgevoerd.";
        }
    }

    private static string FormatItems(string title, List<Item> items, Func<Item, string>? label = null) =>
        items.Count == 0 ? $"{title}: geen." : $"{title}: {string.Join(", ", items.Select(label ?? (x => x.Name)))}.";
}
