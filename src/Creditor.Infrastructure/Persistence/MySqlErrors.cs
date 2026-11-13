using MySqlConnector;

namespace Creditor.Infrastructure.Persistence;

/// <summary>Translates provider errors into stable application conflicts.</summary>
internal static class MySqlErrors
{
    internal static bool IsContention(Exception? exception) =>
        exception is MySqlException { Number: 1205 or 1213 };

    internal static bool IsDuplicate(Exception? exception, params string[] keys) =>
        exception is MySqlException { Number: 1062 } mysql
        && (keys.Length == 0 || keys.Any(key => mysql.Message.Contains(key, StringComparison.Ordinal)));
}
