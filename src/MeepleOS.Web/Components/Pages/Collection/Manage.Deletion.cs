using MeepleOS.BusinessLayer.Services;
using Microsoft.AspNetCore.Components.Web;

namespace MeepleOS.Web.Components.Pages;

public partial class Manage
{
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
        {
            CancelDelete();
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
                    if (!await GameService.DeleteAsync(deleteId))
                    {
                        throw new InvalidOperationException("Bordspel niet gevonden.");
                    }

                    StartNewGame();
                    break;
                case "expansion":
                    if (!await ExpansionService.DeleteAsync(deleteId))
                    {
                        throw new InvalidOperationException("Uitbreiding niet gevonden.");
                    }

                    editExpansionId = 0;
                    LoadExpansion();
                    break;
                case "player":
                    if (!await PlayerService.DeleteAsync(deleteId))
                    {
                        throw new InvalidOperationException("Speler niet gevonden.");
                    }

                    editPlayerId = 0;
                    LoadPlayer();
                    break;
                case "session":
                    if (!await SessionService.DeleteAsync(deleteId))
                    {
                        throw new InvalidOperationException("Potje niet gevonden.");
                    }

                    editSessionId = 0;
                    LoadSession();
                    break;
            }
        }, "delete_" + kind, new { id = deleteId, kind }, "Verwijderd.");
    }

}
