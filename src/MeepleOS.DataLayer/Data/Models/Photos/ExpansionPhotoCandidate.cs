namespace MeepleOS.DataLayer.Data.Models;

public sealed class ExpansionPhotoCandidate
{
    public long Id { get; set; }
    public required string AccountId { get; set; }
    public int ExpansionId { get; set; }
    public ExpansionPhotoSearch Search { get; set; } = null!;
    public required string SourceUrl { get; set; }
    public required byte[] Image { get; set; }
    public required string ContentType { get; set; }
}
