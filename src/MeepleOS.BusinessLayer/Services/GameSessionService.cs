using System.Text.Json;
using MeepleOS.BusinessLayer.Repositories;

namespace MeepleOS.BusinessLayer.Services;

public sealed partial class GameSessionService(IGameSessionRepository sessions)
{
    public Task<GameSessionResult?> GetByIdAsync(int id)
    {
        if (id < 1)
        {
            return Task.FromResult<GameSessionResult?>(null);
        }

        return sessions.GetByIdAsync(id);
    }

    public Task<Dictionary<int, int>> GetPlayCountsByBoardgameAsync()
    {
        return sessions.GetPlayCountsByBoardgameAsync();
    }

    public Task<Dictionary<int, int>> GetUseCountsByExpansionAsync()
    {
        return sessions.GetUseCountsByExpansionAsync();
    }

    public Task<List<DashboardPlayResult>> GetDashboardPlaysAsync()
    {
        return sessions.GetDashboardPlaysAsync();
    }

    public Task<List<GameSessionResult>> GetRecentAsync(int count)
    {
        if (count is < 1 or > 50)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }

        return sessions.GetRecentAsync(count);
    }

    public async Task<GameSessionResult> UpdateNotesAsync(int id, string? notes)
    {
        if (id < 1)
        {
            throw new ArgumentException("Geef een geldig potje-ID op.", nameof(id));
        }

        notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        return await sessions.UpdateNotesAsync(id, notes)
            ?? throw new ArgumentException("Het potje bestaat niet.", nameof(id));
    }

    public async Task<GameSessionResult> UpdateExpansionsAsync(int id, IReadOnlyCollection<int> expansionIds)
    {
        if (id < 1)
        {
            throw new ArgumentException("Geef een geldig potje-ID op.", nameof(id));
        }

        if (expansionIds is null || expansionIds.Any(expansionId => expansionId < 1)
            || expansionIds.Count != expansionIds.Distinct().Count())
        {
            throw new ArgumentException("Geef iedere geldige uitbreiding maximaal eenmaal op.", nameof(expansionIds));
        }

        var current = await sessions.GetByIdAsync(id)
            ?? throw new ArgumentException("Het potje bestaat niet.", nameof(id));
        if (expansionIds.Count > 0)
        {
            var existing = await sessions.GetExistingExpansionIdsAsync(current.BoardGameId, expansionIds);
            if (existing.Count != expansionIds.Count)
            {
                throw new ArgumentException("Een of meer uitbreidingen bestaan niet of horen niet bij dit bordspel.", nameof(expansionIds));
            }
        }

        return await sessions.UpdateExpansionsAsync(id, expansionIds)
            ?? throw new ArgumentException("Het potje bestaat niet meer.", nameof(id));
    }

    public async Task<GameSessionResult> RecordAsync(int boardGameId, DateOnly playedAt,
        IReadOnlyList<SessionPlayerInput> players, IReadOnlyCollection<int>? winnerPlayerIds = null, string? notes = null,
        IReadOnlyCollection<int>? expansionIds = null, ScoreWinRule? scoreWinRule = null)
    {
        expansionIds ??= [];
        var rule = scoreWinRule ?? (await sessions.GetLowestScoreWinsAsync(boardGameId)
            ? ScoreWinRule.Lowest : ScoreWinRule.Highest);
        var winners = SessionWinnerResolver.Resolve(players, winnerPlayerIds, rule);
        await ValidateAsync(boardGameId, playedAt, players, winners, expansionIds);
        notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

        return await sessions.AddAsync(boardGameId, playedAt, notes, players, winners.ToHashSet(), expansionIds);
    }

    public async Task<bool> DeleteAsync(int id)
    {
        if (id < 1)
        {
            throw new ArgumentException("Geef een geldig potje-ID op.", nameof(id));
        }

        if (!await sessions.DeleteAsync(id))
        {
            throw new ArgumentException("Het potje bestaat niet.", nameof(id));
        }

        return true;
    }

    public Task<List<GameSessionResult>> GetAllAsync(int? boardGameId = null, int? playerId = null,
        DateOnly? from = null, DateOnly? to = null)
    {
        if (boardGameId is < 1)
        {
            throw new ArgumentException("Selecteer een geldig bordspel.", nameof(boardGameId));
        }

        if (playerId is < 1)
        {
            throw new ArgumentException("Selecteer een geldige speler.", nameof(playerId));
        }

        if ((from.HasValue && from.Value == default) || (to.HasValue && to.Value == default)
            || (from.HasValue && to.HasValue && from > to))
        {
            throw new ArgumentException("De datumperiode is ongeldig.");
        }

        return sessions.GetAllAsync(boardGameId, playerId, from, to);
    }
}
