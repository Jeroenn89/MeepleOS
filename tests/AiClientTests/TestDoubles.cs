using System.Text.Json;
using MeepleOS.AiClient;
using MeepleOS.BusinessLayer.Services;

sealed class FakePlanner(Plan plan, bool limit) : IPlanner
{
    public int Calls { get; private set; }

    public Task<Plan> PlanAsync(string command, Catalog catalog, DateOnly today, CancellationToken ct = default)
    {
        Calls++;
        return limit ? throw new InvalidOperationException("Gemini API-limiet bereikt (HTTP 429).") : Task.FromResult(plan);
    }
}

sealed class SequencePlanner(params Plan[] plans) : IPlanner, IRequestCounter
{
    private readonly Queue<Plan> remaining = new(plans);
    public List<string> Commands { get; } = [];
    public int RequestCount => Commands.Count;

    public Task<Plan> PlanAsync(string command, Catalog catalog, DateOnly today, CancellationToken ct = default)
    {
        Commands.Add(command);
        return Task.FromResult(remaining.Dequeue());
    }
}

sealed class TimeoutThenReadPlanner : IPlanner, IRequestCounter
{
    public List<string> Commands { get; } = [];
    public int RequestCount => Commands.Count;
    public Task<Plan> PlanAsync(string command, Catalog catalog, DateOnly today, CancellationToken ct = default)
    {
        Commands.Add(command);
        return Commands.Count == 1
            ? Task.FromException<Plan>(new InvalidOperationException("Gemini reageerde niet binnen de wachttijd."))
            : Task.FromResult(new Plan { Actions = [new() { Kind = "get_boardgames" }] });
    }
}

sealed class ReadTestTools(bool tieAtThird = false, bool distinguishTotals = false, bool fullCollection = false) : IMeepleTools
{
    private static readonly object[] Sessions =
    [
        Row(20, (2, false), (3, true)), Row(20, (2, false), (3, true), (6, false)),
        Row(20, (2, false), (3, true), (6, false)), Row(10, (2, false), (3, true), (6, false)),
        Row(10, (2, false), (3, true), (11, false)), Row(1, (2, false), (11, false))
    ];

    public Task<JsonElement> CallAsync(string tool, object? arguments = null, CancellationToken ct = default)
    {
        var args = arguments is null ? JsonSerializer.SerializeToElement(new { }) : JsonSerializer.SerializeToElement(arguments);
        var boardGameId = args.TryGetProperty("boardGameId", out var id) && id.ValueKind == JsonValueKind.Number ? id.GetInt32() : (int?)null;
        object value = tool switch
        {
            "get_my_account" => new { username = "jeroen", playerId = 2, playerName = "Jeroen" },
            "get_boardgames" => new[] { new { id = 1, name = "Carcassonne" }, new { id = 10, name = "De Zoektocht naar El Dorado" }, new { id = 20, name = "Paku Paku" } }
                .Concat(fullCollection ? Enumerable.Range(30, 12).Select(id => new { id, name = $"Testspel {id}" }) : []).ToArray(),
            "get_players" => new[] { new { id = 2, name = "Jeroen" }, new { id = 3, name = "Pallas" }, new { id = 6, name = "Roan" }, new { id = 11, name = "Wim" } },
            "get_game_expansions" => Array.Empty<object>(),
            "get_game_sessions" => (tieAtThird ? Sessions.Append(Row(1, (11, true))) : Sessions)
                .Concat(distinguishTotals ? new[] { Row(10, (2, false), (3, true)), Row(10, (3, true), (11, false)), Row(10, (3, true), (6, false)) } : [])
                .Where(row => boardGameId is null || JsonSerializer.SerializeToElement(row).GetProperty("boardGameId").GetInt32() == boardGameId).ToArray(),
            "get_player_statistics" => new[] { new { playerId = 3, playerName = "Pallas", plays = 13, wins = 8, winPercentage = 100.0 * 8 / 13 } },
            _ => throw new Exception($"Onverwachte MCP-aanroep: {tool}")
        };
        return Task.FromResult(JsonSerializer.SerializeToElement(value));
    }

    private static object Row(int boardGameId, params (int Id, bool Win)[] players) => new
    {
        boardGameId,
        players = players.Select(player => new { playerId = player.Id, isWinner = player.Win }).ToArray()
    };
}

sealed class FakeTools : IMeepleTools
{
    public string SelfPlayerName { get; set; } = "Jeroen";
    public bool CarcassonneOwned { get; set; } = true;
    public string? CatalogBoardgameName { get; set; }
    public List<string> Calls { get; } = [];
    public JsonElement? LastRecord { get; private set; }
    public JsonElement? LastBoardgame { get; private set; }
    public JsonElement? LastBoardgameMutation { get; private set; }
    public List<int> BoardgameMutationIds { get; } = [];
    public bool FailRecord { get; set; }
    public bool ExistingSession { get; set; }
    public bool IncludeElDorado { get; set; } = true;
    public List<Item> ExtraBoardgames { get; } = [];
    public Task<JsonElement> CallAsync(string tool, object? arguments = null, CancellationToken ct = default)
    {
        Calls.Add(tool);
        var args = arguments is null ? JsonDocument.Parse("{}").RootElement : JsonSerializer.SerializeToElement(arguments);
        object response = tool switch
        {
            "get_my_account" => new { username = SelfPlayerName.ToLowerInvariant(), playerId = SelfPlayerName == "Bert" ? 13 : 2, playerName = SelfPlayerName },
            "find_boardgame_in_catalog" => CatalogBoardgameName is not null
                && string.Equals(args.GetProperty("name").GetString(), CatalogBoardgameName, StringComparison.OrdinalIgnoreCase)
                    ? new { id = 25, name = CatalogBoardgameName, minPlayers = 2, maxPlayers = (int?)4, estimatedMinutes = 30 }
                    : null!,
            "get_boardgames" => (IncludeElDorado
                ? new[] { new { id = 1, name = "Carcassonne", isOwned = CarcassonneOwned }, new { id = 8, name = "Munchkin", isOwned = true }, new { id = 10, name = "De Zoektocht naar El Dorado", isOwned = true } }
                : new[] { new { id = 1, name = "Carcassonne", isOwned = CarcassonneOwned }, new { id = 8, name = "Munchkin", isOwned = true } })
                .Concat(ExtraBoardgames.Select(game => new { id = game.Id, name = game.Name, isOwned = game.IsOwned })).ToArray(),
            "get_players" => new[] { new { id = 2, name = "Jeroen" }, new { id = 3, name = "Pallas" }, new { id = 6, name = "Roan" }, new { id = 11, name = "Wim" }, new { id = 12, name = "Nick" }, new { id = 13, name = "Bert" } },
            "get_game_expansions" => new[] { new { id = 7, name = "De Rivier", boardGameId = 1 } },
            "get_game_sessions" => ExistingSession
                ? new object[] { new { boardGameId = 1, playedAt = "2026-11-11", players = new[] { new { playerId = 2 }, new { playerId = 3 } } } }
                : Array.Empty<object>(),
            "add_player" => new { id = 4, name = args.GetProperty("name").GetString() },
            "add_boardgame" => new { id = 5, name = args.GetProperty("name").GetString() },
            "add_existing_boardgame_to_collection" => new { id = 25, name = args.GetProperty("name").GetString() },
            "add_game_expansion" => new { id = 10, name = args.GetProperty("name").GetString() },
            "record_game_session" => new { id = 9 },
            _ => new { id = 10, name = "Uitbreiding" }
        };
        if (tool == "record_game_session")
        {
            if (FailRecord)
            {
                throw new InvalidOperationException("MCP schrijffout");
            }

            LastRecord = args;
        }
        if (tool == "add_boardgame")
        {
            LastBoardgame = args;
        }

        if (tool is "update_boardgame" or "delete_boardgame")
        {
            LastBoardgameMutation = args;
        }

        if (tool is "update_boardgame" or "delete_boardgame")
        {
            BoardgameMutationIds.Add(args.GetProperty("id").GetInt32());
        }

        return Task.FromResult(JsonSerializer.SerializeToElement(response));
    }
}

sealed class LimitHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests));
}

sealed class SlowHandler : HttpMessageHandler
{
    public int Calls { get; private set; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        throw new Exception("Niet bereikbaar na annulering.");
    }
}

sealed class UnavailableHandler : HttpMessageHandler
{
    public int Calls { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));
    }
}

sealed class RecoveringHandler : HttpMessageHandler
{
    public int Calls { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        if (Calls < 3)
        {
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));
        }

        var plan = JsonSerializer.Serialize(new Plan { Actions = [new ActionPlan { Kind = "record_session", Boardgame = "Carcassonne", PlayedAt = "2026-11-11", Players = [new() { Name = "Jeroen" }, new() { Name = "Pallas" }], Winners = ["Jeroen"] }] });
        var response = "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":" + JsonSerializer.Serialize(plan) + "}]}}]}";
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(response) });
    }
}

sealed class FakeGameSearch(params GameSearchHit[] hits) : IGameSearch
{
    public int Calls { get; private set; }
    public IReadOnlyCollection<string>? LastMissing { get; private set; }
    public Task<IReadOnlyList<GameSearchHit>> SearchAsync(string game, IReadOnlyCollection<string> missingFacts, CancellationToken ct = default)
    {
        LastMissing = missingFacts;
        return SearchAsync(game, ct);
    }
    public Task<IReadOnlyList<GameSearchHit>> SearchAsync(string game, CancellationToken ct = default)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<GameSearchHit>>(hits);
    }
}

sealed class TavilyHandler : HttpMessageHandler
{
    public int Calls { get; private set; }
    public string? LastQuery { get; private set; }
    public bool TooManyRequests { get; set; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        if (request.RequestUri?.AbsoluteUri != "https://api.tavily.com/search"
            || request.Headers.Authorization?.Scheme != "Bearer"
            || request.Headers.Authorization.Parameter != "mock-key")
        {
            throw new Exception("Onjuist Tavily-endpoint of authenticatie.");
        }

        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        LastQuery = body.RootElement.GetProperty("query").GetString();
        if (body.RootElement.GetProperty("search_depth").GetString() != "basic"
            || body.RootElement.GetProperty("include_answer").GetBoolean()
            || body.RootElement.GetProperty("include_raw_content").GetBoolean()
            || body.RootElement.GetProperty("auto_parameters").GetBoolean())
        {
            throw new Exception("Tavily gebruikt meer dan de gratis basic Search-functie.");
        }

        if (TooManyRequests)
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests);
        }

        return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("{\"results\":[{\"title\":\"FreakyTown publisher homepage\",\"url\":\"https://publisher.example/\",\"content\":\"FreakyTown 2-4 players, 45 minutes\"},{\"title\":\"FreakyTown\",\"url\":\"https://publisher.example/freakytown\",\"content\":\"FreakyTown 2-4 players, 45 minutes\"}]}")
        };
    }
}

sealed class ScriptedTavilyHandler(Func<string, GameSearchHit[]> results) : HttpMessageHandler
{
    public List<string> Queries { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri?.AbsolutePath == "/extract")
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            { Content = new StringContent("{\"results\":[]}") };
        }

        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        var query = body.RootElement.GetProperty("query").GetString()!;
        Queries.Add(query);
        var payload = JsonSerializer.Serialize(new
        {
            results = results(query).Select(hit => new
            {
                title = hit.Title,
                url = hit.Url,
                content = hit.Content
            })
        });
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(payload) };
    }
}

sealed class ProductPageHandler(string name, string url, string snippet, string page) : HttpMessageHandler
{
    public int SearchCalls { get; private set; }
    public int ExtractCalls { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        object payload;
        if (request.RequestUri?.AbsolutePath == "/search")
        {
            SearchCalls++;
            payload = new { results = new[] { new { title = name, url, content = snippet } } };
        }
        else if (request.RequestUri?.AbsolutePath == "/extract")
        {
            ExtractCalls++;
            payload = new { results = new[] { new { url, raw_content = page } } };
        }
        else
        {
            throw new Exception("Onverwacht Tavily-endpoint.");
        }

        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        { Content = new StringContent(JsonSerializer.Serialize(payload)) });
    }
}

sealed class PlanHandler : HttpMessageHandler
{
    public int Calls { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!request.RequestUri!.AbsoluteUri.Contains("gemini-3.5-flash-lite"))
        {
            throw new Exception("Het Gemini-model is gewijzigd.");
        }

        Calls++;
        var response = JsonSerializer.Serialize(new { candidates = new[] { new { content = new { parts = new[] { new { text = "{\"question\":null,\"actions\":[]}" } } } } } });
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(response) });
    }
}
