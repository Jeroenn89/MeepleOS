namespace MeepleOS.BusinessLayer.Services;

public sealed record RivalryResult(int RivalPlayerId, string RivalPlayerName, int SharedPlays,
    int PlayerWins, int RivalWins, int SharedWins, int OtherWins);

public static class RivalryCalculator
{
    public static List<RivalryResult> Calculate(int playerId, IEnumerable<GameSessionResult> sessions) =>
        sessions
            .Select(session => new
            {
                Session = session,
                Player = session.Players.FirstOrDefault(player => player.PlayerId == playerId)
            })
            .Where(item => item.Player is not null)
            .SelectMany(item => item.Session.Players
                .Where(rival => rival.PlayerId != playerId)
                .Select(rival => new
                {
                    Rival = rival,
                    PlayerWon = item.Player!.IsWinner && !rival.IsWinner,
                    RivalWon = rival.IsWinner && !item.Player!.IsWinner,
                    SharedWon = item.Player!.IsWinner && rival.IsWinner,
                    OtherWon = !item.Player!.IsWinner && !rival.IsWinner
                }))
            .GroupBy(item => item.Rival.PlayerId)
            .Select(group =>
            {
                var playerWins = group.Count(item => item.PlayerWon);
                var rivalWins = group.Count(item => item.RivalWon);
                return new RivalryResult(group.Key, group.First().Rival.PlayerName, group.Count(),
                    playerWins, rivalWins, group.Count(item => item.SharedWon), group.Count(item => item.OtherWon));
            })
            .OrderByDescending(result => result.SharedPlays)
            .ThenByDescending(result => result.PlayerWins + result.RivalWins)
            .ThenBy(result => result.RivalPlayerName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
}
