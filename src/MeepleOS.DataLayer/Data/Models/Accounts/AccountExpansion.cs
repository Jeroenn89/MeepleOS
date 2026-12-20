namespace MeepleOS.DataLayer.Data.Models;

public sealed class AccountExpansion
{
    public required string AccountId { get; set; }
    public MeepleUser Account { get; set; } = null!;
    public int ExpansionId { get; set; }
    public GameExpansion Expansion { get; set; } = null!;
    public bool IsOwned { get; set; } = true;
}
