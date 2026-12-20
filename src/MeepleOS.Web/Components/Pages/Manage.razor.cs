using System.Text.Json;
using MeepleOS.BusinessLayer.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace MeepleOS.Web.Components.Pages;

public partial class Manage
{
    [Parameter, SupplyParameterFromQuery(Name = "sessionId")]
    public int? SelectedSessionId { get; set; }

    [Parameter, SupplyParameterFromQuery(Name = "boardGameId")]
    public int? NewSessionBoardGameId { get; set; }

    [Parameter, SupplyParameterFromQuery(Name = "expansionId")]
    public int? SelectedExpansionId { get; set; }

    private List<BoardgameResult> games = [];
    private List<GameExpansionResult> expansions = [];
    private List<PlayerResult> players = [];
    private List<GameSessionResult> sessions = [];
    private bool gamesLoaded;
    private bool expansionsLoaded;
    private bool playersLoaded;
    private bool sessionsLoaded;
    private List<ParticipantRow> rows = [];
    private HashSet<int> selectedExpansionIds = [];

    private int editGameId;
    private string editGameSearch = "";
    private string gameName = "";
    private int minPlayers = 2;
    private int? maxPlayers = 4;
    private int duration = 45;
    private bool lowestScoreWins;
    private string scoreRuleSelection
    {
        get => lowestScoreWins ? "lowest" : "highest";
        set => lowestScoreWins = value == "lowest";
    }

    private int editExpansionId;
    private int expansionGameId;
    private string expansionGameSearch = "";
    private string expansionName = "";
    private string expansionDescription = "";

    private int editPlayerId;
    private string playerName = "";

    private int editSessionId;
    private int sessionGameId;
    private string sessionGameSearch = "";
    private DateTime sessionDate = DateTime.Today;
    private string notes = "";
    private int addPlayerId;

    private string message = "";
    private string error = "";
    private string? deleteKind;
    private int deleteId;
    private ElementReference cancelDeleteButton;
    private bool focusDeleteDialog;
    private int openSection = -1;

    private string DeleteKindLabel => deleteKind switch
    {
        "game" => "Bordspel",
        "expansion" => "Uitbreiding",
        "player" => "Speler",
        "session" => "Potje",
        _ => "Item"
    };

    private string DeleteItemName => deleteKind switch
    {
        "game" => games.FirstOrDefault(game => game.Id == deleteId)?.Name ?? $"bordspel #{deleteId}",
        "expansion" => expansions.FirstOrDefault(expansion => expansion.Id == deleteId)?.Name ?? $"uitbreiding #{deleteId}",
        "player" => players.FirstOrDefault(player => player.Id == deleteId)?.Name ?? $"speler #{deleteId}",
        "session" => sessions.FirstOrDefault(session => session.Id == deleteId) is { } session
            ? $"{session.BoardGameName} van {session.PlayedAt:dd-MM-yyyy}"
            : $"potje #{deleteId}",
        _ => $"item #{deleteId}"
    };

    private async Task OpenSection(int section)
    {
        if (openSection == section)
        {
            openSection = -1;
            return;
        }
        try
        {
            await EnsureSectionDataAsync(section);
            openSection = section;
            error = "";
        }
        catch (Exception exception) { error = exception.Message; }
    }

    private IEnumerable<BoardgameResult> MatchingGames(string searchTerm) =>
        games.Where(game => game.Name.Contains(searchTerm.Trim(), StringComparison.OrdinalIgnoreCase)).Take(8);

    private void SearchEditGame(ChangeEventArgs eventArgs)
    {
        editGameSearch = eventArgs.Value?.ToString() ?? "";
        if (editGameId == 0)
            return;

        editGameId = 0;
        LoadGame();
    }

    private void ChooseEditGame(int id)
    {
        var game = games.First(game => game.Id == id);
        editGameId = id;
        editGameSearch = game.Name;
        LoadGame();
    }

    private void StartNewGame()
    {
        var newName = editGameId == 0 ? editGameSearch.Trim() : "";
        editGameSearch = "";
        editGameId = 0;
        LoadGame();
        gameName = newName;
        openSection = 0;
        error = "";
    }

    private void SearchExpansionGame(ChangeEventArgs eventArgs)
    {
        expansionGameSearch = eventArgs.Value?.ToString() ?? "";
        expansionGameId = 0;
    }

    private void ChooseExpansionGame(int id)
    {
        expansionGameId = id;
        expansionGameSearch = games.First(game => game.Id == id).Name;
    }

    private void SearchSessionGame(ChangeEventArgs eventArgs)
    {
        sessionGameSearch = eventArgs.Value?.ToString() ?? "";
        if (sessionGameId != 0)
            selectedExpansionIds.Clear();
        sessionGameId = 0;
    }

    private void ChooseSessionGame(int id)
    {
        sessionGameId = id;
        sessionGameSearch = games.First(game => game.Id == id).Name;
    }

    protected override async Task OnInitializedAsync()
    {
        if (SelectedExpansionId is > 0)
            await EnsureSectionDataAsync(1);
        if (SelectedSessionId is > 0 || NewSessionBoardGameId is > 0)
            await EnsureSectionDataAsync(3);
        if (SelectedExpansionId is int expansionId && expansions.Any(expansion => expansion.Id == expansionId))
        {
            editExpansionId = expansionId;
            LoadExpansion();
            openSection = 1;
        }
        else if (SelectedSessionId is int selectedId && sessions.Any(session => session.Id == selectedId))
        {
            editSessionId = selectedId;
            LoadSession();
            openSection = 3;
        }
        else if (NewSessionBoardGameId is int boardGameId && games.Any(game => game.Id == boardGameId))
        {
            ChooseSessionGame(boardGameId);
            openSection = 3;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!focusDeleteDialog)
            return;

        focusDeleteDialog = false;
        await cancelDeleteButton.FocusAsync();
    }

    private async Task EnsureSectionDataAsync(int section)
    {
        if (section is (0 or 1 or 3) && !gamesLoaded)
        {
            games = await GameService.GetAllAsync();
            gamesLoaded = true;
        }
        if (section is (1 or 3) && !expansionsLoaded)
        {
            expansions = await ExpansionService.GetAllAsync();
            expansionsLoaded = true;
        }
        if (section is (2 or 3) && !playersLoaded)
        {
            players = await PlayerService.GetAllAsync();
            playersLoaded = true;
        }
        if (section == 3 && !sessionsLoaded)
        {
            sessions = await SessionService.GetAllAsync();
            sessionsLoaded = true;
        }
    }

    private async Task ReloadLoadedAsync()
    {
        if (gamesLoaded) games = await GameService.GetAllAsync();
        if (expansionsLoaded) expansions = await ExpansionService.GetAllAsync();
        if (playersLoaded)
        {
            players = await PlayerService.GetAllAsync();
            foreach (var row in rows)
                row.Name = players.FirstOrDefault(player => player.Id == row.Id)?.Name ?? row.Name;
            rows = rows.Where(row => players.Any(player => player.Id == row.Id)).ToList();
        }
        if (sessionsLoaded) sessions = await SessionService.GetAllAsync();
    }

    private void ConfirmDeleteGame() => ConfirmDelete("game", editGameId);
    private void ConfirmDeleteExpansion() => ConfirmDelete("expansion", editExpansionId);
    private void ConfirmDeletePlayer() => ConfirmDelete("player", editPlayerId);
    private void ConfirmDeleteSession() => ConfirmDelete("session", editSessionId);

    private void ConfirmDelete(string kind, int id)
    {
        deleteKind = kind;
        deleteId = id;
        focusDeleteDialog = true;
        error = "";
    }

    private void CancelDelete() => deleteKind = null;

    private void HandleDeleteDialogKeyDown(KeyboardEventArgs eventArgs)
    {
        if (eventArgs.Key == "Escape")
            CancelDelete();
    }

    private async Task Run(Func<Task> action, string operation, object? parameters,
        string successMessage = "Opgeslagen.")
    {
        error = "";
        message = "";
        string accountId;
        try
        {
            accountId = await AccountContext.GetAccountIdAsync();
            await action();
        }
        catch (Exception exception)
        {
            if (await TryAccountId() is { } failedAccount)
                await ActivityLog.LogAsync(failedAccount, operation, parameters, "Failed", exception.GetType().Name);
            error = exception.Message;
            return;
        }
        await ActivityLog.LogAsync(accountId, operation, parameters);
        try { await ReloadLoadedAsync(); message = successMessage; }
        catch (Exception exception) { error = exception.Message; }

        async Task<string?> TryAccountId()
        {
            try { return await AccountContext.GetAccountIdAsync(); }
            catch { return null; }
        }
    }
    private async Task Delete()
    {
        var kind = deleteKind;
        deleteKind = null;
        await Run(async () =>
        {
            switch (kind)
            {
                case "game":
                    if (!await GameService.DeleteAsync(deleteId)) throw new InvalidOperationException("Bordspel niet gevonden.");
                    StartNewGame();
                    break;
                case "expansion":
                    if (!await ExpansionService.DeleteAsync(deleteId)) throw new InvalidOperationException("Uitbreiding niet gevonden.");
                    editExpansionId = 0;
                    LoadExpansion();
                    break;
                case "player":
                    if (!await PlayerService.DeleteAsync(deleteId)) throw new InvalidOperationException("Speler niet gevonden.");
                    editPlayerId = 0;
                    LoadPlayer();
                    break;
                case "session":
                    if (!await SessionService.DeleteAsync(deleteId)) throw new InvalidOperationException("Potje niet gevonden.");
                    editSessionId = 0;
                    LoadSession();
                    break;
            }
        }, "delete_" + kind, new { id = deleteId, kind }, "Verwijderd.");
    }

    private sealed class ParticipantRow(int id, string name)
    {
        public int Id { get; } = id;
        public string Name { get; set; } = name;
        public bool Winner { get; set; }
        public int? Score { get; set; }
        public int? Position { get; set; }
    }
}
