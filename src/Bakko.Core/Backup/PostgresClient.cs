using Bakko.Core.Models;
using Npgsql;

namespace Bakko.Core.Backup;

/// <summary>Consultas diretas ao servidor: testar conexão e listar bancos.</summary>
public static class PostgresClient
{
    private static string ConnectionString(ServerConnection server, string password) =>
        new NpgsqlConnectionStringBuilder
        {
            Host = server.Host,
            Port = server.Port,
            Username = server.Username,
            Password = password,
            Database = string.IsNullOrWhiteSpace(server.MaintenanceDatabase) ? "postgres" : server.MaintenanceDatabase,
            Timeout = 8,
            Pooling = false,
            ApplicationName = "Bakko",
        }.ConnectionString;

    /// <summary>Retorna a versão do servidor (ex.: "14.10").</summary>
    public static async Task<string> TestAsync(ServerConnection server, string password, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(ConnectionString(server, password));
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SHOW server_version", conn);
        return (await cmd.ExecuteScalarAsync(ct))?.ToString() ?? "?";
    }

    public static async Task<List<string>> ListDatabasesAsync(ServerConnection server, string password, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(ConnectionString(server, password));
        await conn.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            "SELECT datname FROM pg_database WHERE NOT datistemplate AND datallowconn ORDER BY datname", conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        var names = new List<string>();
        while (await reader.ReadAsync(ct))
            names.Add(reader.GetString(0));
        return names;
    }
}
