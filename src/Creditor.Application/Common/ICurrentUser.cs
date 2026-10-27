namespace Creditor.Application.Common;

/// <summary>Identifies the authenticated actor and business from validated claims.</summary>
public interface ICurrentUser
{
    Guid UserId { get; }
    Guid BusinessId { get; }
}
