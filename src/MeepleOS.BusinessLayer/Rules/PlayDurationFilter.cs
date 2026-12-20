namespace MeepleOS.BusinessLayer.Services;

public enum PlayDurationCategory { All, Short, Medium, Long }

public static class PlayDurationFilter
{
    public static bool Matches(int? minutes, PlayDurationCategory category) => category switch
    {
        PlayDurationCategory.All => true,
        PlayDurationCategory.Short => minutes is >= 1 and < 30,
        PlayDurationCategory.Medium => minutes is >= 30 and < 60,
        PlayDurationCategory.Long => minutes is >= 60,
        _ => false
    };

    public static List<GameSessionResult> Apply(IEnumerable<GameSessionResult> history,
        IReadOnlyDictionary<int, int> minutesByGame, PlayDurationCategory category) =>
        history.Where(session => Matches(minutesByGame.TryGetValue(session.BoardGameId, out var minutes)
            ? minutes : null, category)).ToList();
}
