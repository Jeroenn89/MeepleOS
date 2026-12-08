namespace MeepleOS.DataLayer.Data.Models;

public sealed class AccountExpansionPhoto
{
    public required string AccountId { get; set; }
    public MeepleUser Account { get; set; } = null!;
    public int ExpansionId { get; set; }
    public GameExpansion Expansion { get; set; } = null!;
    public required byte[] Photo { get; set; }
    public required string PhotoContentType { get; set; }
    public required string PhotoVersion { get; set; }
}
