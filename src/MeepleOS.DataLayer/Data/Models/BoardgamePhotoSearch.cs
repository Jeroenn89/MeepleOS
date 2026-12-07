namespace MeepleOS.DataLayer.Data.Models;

public sealed class BoardgamePhotoSearch
{
    public required string AccountId { get; set; }
    public MeepleUser Account { get; set; } = null!;
    public int BoardGameId { get; set; }
    public Boardgame BoardGame { get; set; } = null!;
    public string Status { get; set; } = "pending";
    public string? CandidatesJson { get; set; }
    public DateTime? LastAttemptUtc { get; set; }
    public int Attempts { get; set; }
    public string? Error { get; set; }
}
