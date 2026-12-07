namespace MeepleOS.DataLayer.Data.Models;

public sealed class BoardgamePhotoCandidate
{
    public long Id { get; set; }
    public required string AccountId { get; set; }
    public int BoardGameId { get; set; }
    public BoardgamePhotoSearch Search { get; set; } = null!;
    public required string SourceUrl { get; set; }
    public required byte[] Image { get; set; }
    public required string ContentType { get; set; }
}
