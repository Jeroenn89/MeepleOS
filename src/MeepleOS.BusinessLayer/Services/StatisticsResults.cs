namespace MeepleOS.BusinessLayer.Services;

public sealed record PlayerStatistics(int PlayerId, string PlayerName, int Plays, int Wins, double WinPercentage);

public sealed record BoardgameWinner(int PlayerId, string PlayerName, int Wins);

public sealed record BoardgameStatistics(int BoardGameId, string BoardGameName, int Plays,
    int UniquePlayers, List<BoardgameWinner> TopWinners);

public sealed record LeaderboardEntry(int Rank, int PlayerId, string PlayerName, int Plays,
    int Wins, double WinPercentage);

public sealed record PlayCount(string Period, int Plays);

public sealed record PopularBoardgame(int BoardGameId, string BoardGameName, int Plays);

public sealed record PlayStatistics(int TotalPlays, List<PlayCount> PlaysByPeriod,
    List<PopularBoardgame> MostPlayedBoardgames);

public sealed record FilteredStatistics(int TotalPlays, int Wins, List<PlayCount> PlaysByPeriod,
    List<PopularBoardgame> MostPlayedBoardgames, List<PlayerStatistics> Players);

