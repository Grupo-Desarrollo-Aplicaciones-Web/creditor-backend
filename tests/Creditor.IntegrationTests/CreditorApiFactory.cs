using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

namespace Creditor.IntegrationTests;

/// <summary>Runs the complete HTTP pipeline against an isolated relational database.</summary>
public sealed class CreditorApiFactory : WebApplicationFactory<Program>
{
    internal const string SigningKey = "OnlyForIsolatedIntegrationTests-0123456789-ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private readonly bool _ownsDatabase;
    private readonly string? _postgresConnection;
    private readonly string? _mysqlConnection;
    private readonly MySqlDatabase? _ownedMySql;

    public CreditorApiFactory(string? databasePath = null, string? postgresConnection = null, string? mysqlConnection = null, bool forceSqlite = false)
    {
        _ownsDatabase = databasePath is null;
        _postgresConnection = postgresConnection;
        _mysqlConnection = mysqlConnection;
        var mysqlDefault = Environment.GetEnvironmentVariable("CREDITOR_TEST_MYSQL");
        if (!forceSqlite && databasePath is null && postgresConnection is null && mysqlConnection is null
            && !string.IsNullOrWhiteSpace(mysqlDefault))
        {
            _ownedMySql = MySqlDatabase.Create(mysqlDefault);
            _mysqlConnection = _ownedMySql.ConnectionString;
        }
        DatabasePath = databasePath ?? CreateDatabasePath();
        StoragePath = Path.Combine(Path.GetDirectoryName(DatabasePath)!, Path.GetFileNameWithoutExtension(DatabasePath) + "-attachments");
    }

    public string DatabasePath { get; }
    public string StoragePath { get; }

    public static string CreateDatabasePath()
    {
        var directory = Path.Combine(Path.GetTempPath(), "creditor-api-tests");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, $"{Guid.NewGuid():N}.db");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Database:Provider"] = _mysqlConnection is not null ? "MySql" : _postgresConnection is null ? "Sqlite" : "Postgres",
            ["Database:MigrateOnStartup"] = "true",
            ["ConnectionStrings:Creditor"] = _mysqlConnection ?? _postgresConnection ?? $"Data Source={DatabasePath};Default Timeout=20;Pooling=False",
            ["Jwt:SigningKey"] = SigningKey,
            ["Jwt:Issuer"] = "creditor-api",
            ["Jwt:Audience"] = "creditor-web-app",
            ["Jwt:ExpirationMinutes"] = "60",
            ["Swagger:Enabled"] = "true",
            ["Storage:RootPath"] = StoragePath,
            ["Cors:AllowedOrigins:0"] = "http://localhost:5174"
        };

        builder.UseEnvironment("Testing");
        foreach (var pair in settings)
            builder.UseSetting(pair.Key, pair.Value);

        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings));
    }

    public HttpClient CreateApiClient() => CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false
    });

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _ownedMySql?.Dispose();
        if (disposing && _ownsDatabase)
            DeleteDatabase(DatabasePath);
    }

    public static void DeleteDatabase(string databasePath)
    {
        SqliteConnection.ClearAllPools();
        foreach (var path in new[] { databasePath, databasePath + "-wal", databasePath + "-shm" })
            if (File.Exists(path)) File.Delete(path);

        var storagePath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(databasePath)!,
            Path.GetFileNameWithoutExtension(databasePath) + "-attachments"));
        var expectedRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "creditor-api-tests"));
        var folderName = Path.GetFileName(storagePath);
        if (!string.Equals(Path.GetDirectoryName(storagePath), expectedRoot, StringComparison.OrdinalIgnoreCase)
            || !folderName.EndsWith("-attachments", StringComparison.Ordinal)
            || !Guid.TryParseExact(folderName[..^"-attachments".Length], "N", out _))
            throw new InvalidOperationException("Refusing to remove an attachment directory outside this test's temporary root.");
        if (Directory.Exists(storagePath)) Directory.Delete(storagePath, recursive: true);
    }
}
