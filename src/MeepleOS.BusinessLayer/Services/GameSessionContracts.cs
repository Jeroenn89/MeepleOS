namespace MeepleOS.BusinessLayer.Services;

public sealed record SessionPlayerInput(int PlayerId, int? Score = null, int? Position = null);

public sealed record SessionPlayerResult(int Id, int PlayerId, string PlayerName, int? Score,
    int? Position, bool IsWinner);

public sealed record GameSessionResult(int Id, int BoardGameId, string BoardGameName,
    DateOnly PlayedAt, string? Notes, List<SessionPlayerResult> Players,
    List<GameExpansionResult> Expansions);

public sealed record DashboardWinnerResult(int PlayerId, string PlayerName);
public sealed record DashboardPlayResult(int BoardGameId, string BoardGameName,
    DateOnly PlayedAt, List<DashboardWinnerResult> Winners);

public enum ScoreWinRule { Highest, Lowest }

