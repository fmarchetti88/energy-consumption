using System.Data.Common;
using System.Reflection;
using Dapper;
using MySqlConnector;

namespace Energy.Api.Data;

public sealed class Database(IConfiguration configuration)
{
    private readonly string _connectionString = configuration.GetConnectionString("Default")
        is { Length: > 0 } cs ? cs : throw new InvalidOperationException("Connection string 'ConnectionStrings:Default' mancante.");

    public async Task<DbConnection> OpenAsync(CancellationToken ct = default)
    {
        var conn = new MySqlConnection(_connectionString);
        await conn.OpenAsync(ct);
        return conn;
    }
}

/// <summary>Applica all'avvio gli script SQL numerati non ancora eseguiti (Data/Migrations/NNN_nome.sql).</summary>
public sealed class Migrator(Database db, ILogger<Migrator> logger)
{
    public async Task MigrateAsync(CancellationToken ct = default)
    {
        await using var conn = await db.OpenAsync(ct);
        await conn.ExecuteAsync("""
            CREATE TABLE IF NOT EXISTS schema_migrations (
                version INT PRIMARY KEY,
                name VARCHAR(200) NOT NULL,
                applied_at DATETIME NOT NULL
            )
            """);
        var applied = (await conn.QueryAsync<int>("SELECT version FROM schema_migrations")).ToHashSet();

        var assembly = Assembly.GetExecutingAssembly();
        var scripts = assembly.GetManifestResourceNames()
            .Where(n => n.Contains(".Data.Migrations.") && n.EndsWith(".sql"))
            .Select(n => (Resource: n, Name: n.Split(".Data.Migrations.")[1]))
            .Select(x => (x.Resource, x.Name, Version: int.Parse(x.Name[..3])))
            .OrderBy(x => x.Version);

        foreach (var (resource, name, version) in scripts)
        {
            if (applied.Contains(version)) continue;
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            var sql = await reader.ReadToEndAsync(ct);
            logger.LogInformation("Applico la migrazione {Name}", name);
            foreach (var statement in sql.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                await conn.ExecuteAsync(statement);
            await conn.ExecuteAsync(
                "INSERT INTO schema_migrations (version, name, applied_at) VALUES (@version, @name, UTC_TIMESTAMP())",
                new { version, name });
        }
    }
}
