namespace MeepleOS.BusinessLayer.Services;

public static class SessionWinnerResolver
{
    public static IReadOnlyCollection<int> Resolve(IReadOnlyList<SessionPlayerInput> players,
        IReadOnlyCollection<int>? explicitWinners, ScoreWinRule rule = ScoreWinRule.Highest)
    {
        if (explicitWinners is { Count: > 0 })
        {
            return explicitWinners;
        }

        if (players.Count == 0 || players.Any(player => !player.Score.HasValue))
        {
            throw new ArgumentException("Wie heeft gewonnen? Geef een winnaar of de score van iedere deelnemer op.", nameof(explicitWinners));
        }

        var winningScore = rule == ScoreWinRule.Lowest
            ? players.Min(player => player.Score!.Value) : players.Max(player => player.Score!.Value);
        return players.Where(player => player.Score == winningScore).Select(player => player.PlayerId).ToArray();
    }
}

