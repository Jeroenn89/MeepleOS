namespace MeepleOS.DataLayer.Data.Models;

public sealed class Boardgame
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public int MinPlayers { get; set; }
    public int? MaxPlayers { get; set; }
    public int EstimatedMinutes { get; set; }
    public bool LowestScoreWins { get; set; }
    public string? Description { get; set; }
    public bool IsPublishedInCatalog { get; set; }
    public string? CreatedByAccountId { get; set; }
    public byte[]? DefaultPhoto { get; set; }
    public string? DefaultPhotoContentType { get; set; }
    public string? DefaultPhotoVersion { get; set; }
}
