using MeepleOS.BusinessLayer.Services;
using MeepleOS.Web.Services;
using Microsoft.AspNetCore.Components;
using System.Text.Json;

namespace MeepleOS.Web.Components.Pages;

public partial class SessionDetail
{
    [Parameter]
    public int Id
    {
        get;
        set;
    }
    GameSessionResult? session;
    private string? photoUrl;
    private HashSet<int> expansionPhotoIds = [];
    private HashSet<int> playerPhotoIds = [];
    private bool editingNotes;
    private bool savingNotes;
    private string noteDraft = "";
    private string? noteError;
    private List<GameExpansionResult> availableExpansions = [];
    private HashSet<int> selectedExpansionIds = [];
    private bool editingExpansions;
    private bool savingExpansions;
    private string? expansionError;
    private List<PlayerResult> availablePlayers = [];
    private List<ParticipantRow> participantRows = [];
    private int selectedPlayerId;
    private bool editingParticipants;
    private bool savingParticipants;
    private string? participantError;

    protected override async Task OnParametersSetAsync()
    {
        session = await Sessions.GetByIdAsync(Id);
        playerPhotoIds = session is not null && session.Players.Count > 0
            ? await PlayerPhotos.GetAvailablePlayerIdsAsync() : [];
        photoUrl = session is not null && await Photos.HasEffectiveAsync(session.BoardGameId)
            ? $"/games/cover/{session.BoardGameId}" : null;
        expansionPhotoIds = session is not null && session.Expansions.Count > 0
            ? await ExpansionPhotos.GetAvailableIdsAsync() : [];
        editingNotes = false;
        noteDraft = session?.Notes ?? "";
        noteError = null;
        editingExpansions = false;
        selectedExpansionIds = session?.Expansions.Select(x => x.Id).ToHashSet() ?? [];
        expansionError = null;
        editingParticipants = false;
        participantRows = [];
        selectedPlayerId = 0;
        participantError = null;
    }

    private void EditNotes()
    {
        noteDraft = session?.Notes ?? "";
        noteError = null;
        editingNotes = true;
    }

    private void CancelNotes()
    {
        editingNotes = false;
        noteError = null;
    }

    private Task SaveNotes() => UpdateNotes(noteDraft);

    private Task DeleteNotes() => UpdateNotes(null);

    private async Task UpdateNotes(string? notes)
    {
        if (session is null || savingNotes)
        {
            return;
        }

        savingNotes = true;
        noteError = null;
        try
        {
            session = await Sessions.UpdateNotesAsync(session.Id, notes);
            noteDraft = session.Notes ?? "";
            editingNotes = false;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            noteError = ex.Message;
        }
        finally
        {
            savingNotes = false;
        }
    }

    private async Task EditExpansions()
    {
        if (session is null)
        {
            return;
        }

        expansionError = null;
        try
        {
            availableExpansions = await Expansions.GetAllAsync(session.BoardGameId);
            selectedExpansionIds = session.Expansions.Select(x => x.Id).ToHashSet();
            editingExpansions = true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            expansionError = ex.Message;
        }
    }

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

    private void CancelExpansions()
    {
        editingExpansions = false;
        expansionError = null;
    }

    private Task SaveExpansions() => UpdateExpansions(selectedExpansionIds.ToArray());

    private Task DeleteExpansions() => UpdateExpansions([]);

    private async Task UpdateExpansions(IReadOnlyCollection<int> expansionIds)
    {
        if (session is null || savingExpansions)
        {
            return;
        }

        savingExpansions = true;
        expansionError = null;
        try
        {
            session = await Sessions.UpdateExpansionsAsync(session.Id, expansionIds);
            expansionPhotoIds = session.Expansions.Count > 0
                ? await ExpansionPhotos.GetAvailableIdsAsync() : [];
            selectedExpansionIds = session.Expansions.Select(x => x.Id).ToHashSet();
            editingExpansions = false;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            expansionError = ex.Message;
        }
        finally
        {
            savingExpansions = false;
        }
    }

    private async Task EditParticipants()
    {
        if (session is null)
        {
            return;
        }

        participantError = null;
        try
        {
            availablePlayers = await Players.GetAllAsync();
            participantRows = session.Players.Select(player => new ParticipantRow
            {
                PlayerId = player.PlayerId,
                Name = player.PlayerName,
                Score = player.Score,
                Position = player.Position,
                IsWinner = player.IsWinner
            }).ToList();
            selectedPlayerId = 0;
            editingParticipants = true;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            participantError = ex.Message;
        }
    }

    private void AddParticipant()
    {
        var player = availablePlayers.FirstOrDefault(player => player.Id == selectedPlayerId);
        if (player is null || participantRows.Any(row => row.PlayerId == player.Id))
        {
            return;
        }

        participantRows.Add(new ParticipantRow { PlayerId = player.Id, Name = player.Name });
        selectedPlayerId = 0;
    }

    private void RemoveParticipant(int playerId) => participantRows.RemoveAll(row => row.PlayerId == playerId);

    private void CancelParticipants()
    {
        editingParticipants = false;
        participantError = null;
    }

    private async Task SaveParticipants()
    {
        if (session is null || savingParticipants || participantRows.Count == 0 || !participantRows.Any(row => row.IsWinner))
        {
            return;
        }

        savingParticipants = true;
        participantError = null;
        try
        {
            var changes = JsonSerializer.SerializeToElement(new
            {
                players = participantRows.Select(row => new { playerId = row.PlayerId, score = row.Score, position = row.Position }).ToArray(),
                winnerPlayerIds = participantRows.Where(row => row.IsWinner).Select(row => row.PlayerId).ToArray()
            });
            session = await Sessions.UpdateAsync(session.Id, changes);
            editingParticipants = false;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            participantError = ex.Message;
        }
        finally
        {
            savingParticipants = false;
        }
    }

    private sealed class ParticipantRow
    {
        public int PlayerId { get; set; }
        public string Name { get; set; } = "";
        public int? Score { get; set; }
        public int? Position { get; set; }
        public bool IsWinner { get; set; }
    }
}
