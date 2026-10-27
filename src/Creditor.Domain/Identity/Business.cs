namespace Creditor.Domain.Identity;

/// <summary>A business whose members share suppliers and accounts payable.</summary>
public sealed class Business
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}
