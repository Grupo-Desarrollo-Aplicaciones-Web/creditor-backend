using Creditor.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace Creditor.IntegrationTests;

/// <summary>Owns only a generated database on a loopback MySQL instance.</summary>
internal sealed class MySqlDatabase : IDisposable, IAsyncDisposable
{
    internal const string ConnectionVariable = "CREDITOR_MIGRATION_MYSQL";
    private readonly string _name = $"creditor_test_{Guid.NewGuid():N}";
    private readonly string _admin;

    private MySqlDatabase(string admin)
    {
        var settings = new MySqlConnectionStringBuilder(admin);
        if (settings.Server is not ("localhost" or "127.0.0.1" or "::1") || !string.IsNullOrEmpty(settings.Database))
            throw new InvalidOperationException("MySQL tests require a loopback connection without a database name.");
        settings.Pooling = false;
        _admin = settings.ConnectionString;
        settings.Database = _name;
        ConnectionString = settings.ConnectionString;
    }

    internal string ConnectionString { get; }

    internal static MySqlDatabase Create(string admin)
    {
        var database = new MySqlDatabase(admin);
        using var connection = new MySqlConnection(database._admin);
        connection.Open();
        using var command = new MySqlCommand($"CREATE DATABASE `{database._name}` CHARACTER SET utf8mb4", connection);
        command.ExecuteNonQuery();
        return database;
    }

    internal static MySqlDatabase Create() => Create(Environment.GetEnvironmentVariable(ConnectionVariable)
        ?? throw new InvalidOperationException($"Set {ConnectionVariable}."));

    internal CreditorDbContext Context() => new(new DbContextOptionsBuilder<CreditorDbContext>()
        .UseMySql(ConnectionString, new MySqlServerVersion(new Version(8, 4, 0)),
            provider => provider.MigrationsAssembly("Creditor.Migrations.MySql")).Options);

    internal async Task ExecuteAsync(string sql)
    {
        await using var connection = new MySqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new MySqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public void Dispose()
    {
        using var connection = new MySqlConnection(_admin);
        connection.Open();
        using var command = new MySqlCommand($"DROP DATABASE IF EXISTS `{_name}`", connection);
        command.ExecuteNonQuery();
    }
    public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
}
