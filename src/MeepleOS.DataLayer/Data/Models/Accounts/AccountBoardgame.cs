namespace MeepleOS.DataLayer.Data.Models;

public sealed class AccountBoardgame
{
    public required string AccountId { get; set; }
    public MeepleUser Account { get; set; } = null!;
    public int BoardGameId { get; set; }
    public Boardgame BoardGame { get; set; } = null!;
    public bool IsOwned { get; set; } = true;
    public byte[]? Photo { get; set; }
    public string? PhotoContentType { get; set; }
    public string? PhotoVersion { get; set; }
    public bool PhotoMarginsChecked { get; set; }
}
