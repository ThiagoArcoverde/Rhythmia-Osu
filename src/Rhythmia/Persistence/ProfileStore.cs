using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Rhythmia.Persistence;

public sealed class ProfileStore
{
    private readonly string connectionString;

    public ProfileStore(string path)
    {
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        connectionString = new SqliteConnectionStringBuilder { DataSource = fullPath }.ToString();
    }

    public async Task InitializeAsync()
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS profiles (
                discord_id TEXT PRIMARY KEY NOT NULL,
                osu_username TEXT NOT NULL
            );
            """;
        await command.ExecuteNonQueryAsync();
    }

    public async Task<string?> GetAsync(ulong discordId)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT osu_username FROM profiles WHERE discord_id = $id";
        command.Parameters.AddWithValue("$id", discordId.ToString(CultureInfo.InvariantCulture));
        return await command.ExecuteScalarAsync() as string;
    }

    public async Task SaveAsync(ulong discordId, string username)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO profiles (discord_id, osu_username) VALUES ($id, $username)
            ON CONFLICT(discord_id) DO UPDATE SET osu_username = excluded.osu_username;
            """;
        command.Parameters.AddWithValue("$id", discordId.ToString(CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$username", username);
        await command.ExecuteNonQueryAsync();
    }
}
