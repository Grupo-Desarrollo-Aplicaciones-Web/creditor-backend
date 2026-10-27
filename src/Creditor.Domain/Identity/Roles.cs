namespace Creditor.Domain.Identity;

/// <summary>Application roles; new public registrations can only own a new business.</summary>
public static class Roles
{
    public const string Owner = "Owner";
    public const string FinanceAdmin = "FinanceAdmin";
    public const string Viewer = "Viewer";
    public static readonly string[] All = [Owner, FinanceAdmin, Viewer];
}
