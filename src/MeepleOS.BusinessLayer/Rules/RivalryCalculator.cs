namespace MeepleOS.BusinessLayer.Services;

public sealed record RivalryResult(int RivalPlayerId, string RivalPlayerName, int SharedPlays,
    int PlayerWins, int RivalWins, int SharedWins, int OtherWins);

public static class RivalryCalculator
{
    public static List<RivalryResult> Calculate(int playerId, IEnumerable<GameSessionResult> sessions)
    {
        var totalsByRival = new Dictionary<int, RivalryTotals>();

        foreach (var session in sessions)
        {
            var selectedPlayer = session.Players.FirstOrDefault(player => player.PlayerId == playerId);
            if (selectedPlayer is null)
            {
                continue;
            }

            foreach (var rival in session.Players.Where(player => player.PlayerId != playerId))
            {
                if (!totalsByRival.TryGetValue(rival.PlayerId, out var totals))
                {
                    totals = new RivalryTotals(rival.PlayerName);
                    totalsByRival.Add(rival.PlayerId, totals);
                }

                totals.SharedPlays++;
                if (selectedPlayer.IsWinner && rival.IsWinner)
                {
                    totals.SharedWins++;
                }
                else if (selectedPlayer.IsWinner)
                {
                    totals.PlayerWins++;
                }
                else if (rival.IsWinner)
                {
                    totals.RivalWins++;
                }
                else
                {
                    totals.OtherWins++;
                }
            }
        }

        return totalsByRival.Select(pair => new RivalryResult(pair.Key, pair.Value.Name,
                pair.Value.SharedPlays, pair.Value.PlayerWins, pair.Value.RivalWins,
                pair.Value.SharedWins, pair.Value.OtherWins))
            .OrderByDescending(result => result.SharedPlays)
            .ThenByDescending(result => result.PlayerWins + result.RivalWins)
            .ThenBy(result => result.RivalPlayerName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private sealed class RivalryTotals(string name)
    {
        public string Name { get; } = name;
        public int SharedPlays { get; set; }
        public int PlayerWins { get; set; }
        public int RivalWins { get; set; }
        public int SharedWins { get; set; }
        public int OtherWins { get; set; }
    }
}
