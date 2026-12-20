namespace MeepleOS.DataLayer.Data.Models;

public sealed class ExpansionPhotoSearch
{
    public required string AccountId { get; set; }
    public MeepleUser Account { get; set; } = null!;
    public int ExpansionId { get; set; }
    public GameExpansion Expansion { get; set; } = null!;
    public string Status { get; set; } = "pending";
    public string? CandidatesJson { get; set; }
    public DateTime? LastAttemptUtc { get; set; }
    public int Attempts { get; set; }
    public string? Error { get; set; }
}
