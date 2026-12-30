using System.Globalization;
using Microsoft.Data.Sqlite;
using Rhythmia.Api;

namespace Rhythmia.Persistence;

/// <summary>Length and BPM per map and mod. They are the same for every player, so each one is only paid for once.</summary>
public sealed class MapDetailStore
{
    // Unranked maps can still be edited, so details are not kept forever.
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(90);

    private readonly string connectionString;
    private readonly TimeProvider clock;

    public MapDetailStore(string path, TimeProvider? timeProvider = null)
    {
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        connectionString = new SqliteConnectionStringBuilder { DataSource = fullPath }.ToString();
        clock = timeProvider ?? TimeProvider.System;
    }

    public async Task InitializeAsync()
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS map_details (
                beatmap_id INTEGER NOT NULL,
                variant TEXT NOT NULL,
                bpm REAL NOT NULL,
                length_s REAL NOT NULL,
                fetched_at INTEGER NOT NULL,
                PRIMARY KEY (beatmap_id, variant)
            ) WITHOUT ROWID;
            """;
        await command.ExecuteNonQueryAsync();
    }

    public async Task<MapDetail?> GetAsync(long beatmapId, string? variant, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT bpm, length_s FROM map_details
            WHERE beatmap_id = $id AND variant = $variant AND fetched_at > $oldest
            """;
        command.Parameters.AddWithValue("$id", beatmapId);
        command.Parameters.AddWithValue("$variant", Key(variant));
        command.Parameters.AddWithValue("$oldest", (clock.GetUtcNow() - MaxAge).ToUnixTimeSeconds());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new MapDetail { BeatmapId = beatmapId, Bpm = reader.GetDouble(0), LengthS = reader.GetDouble(1) }
            : null;
    }

    /// <summary>Incomplete details are not saved, so they are looked up again next time.</summary>
    public async Task SaveAsync(long beatmapId, string? variant, MapDetail detail, CancellationToken cancellationToken = default)
    {
        if (detail.Bpm is not { } bpm || detail.LengthS is not { } length || !double.IsFinite(bpm) || !double.IsFinite(length))
            return;
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO map_details (beatmap_id, variant, bpm, length_s, fetched_at)
            VALUES ($id, $variant, $bpm, $length, $now)
            ON CONFLICT(beatmap_id, variant) DO UPDATE SET
                bpm = excluded.bpm, length_s = excluded.length_s, fetched_at = excluded.fetched_at;
            """;
        command.Parameters.AddWithValue("$id", beatmapId);
        command.Parameters.AddWithValue("$variant", Key(variant));
        command.Parameters.AddWithValue("$bpm", bpm);
        command.Parameters.AddWithValue("$length", length);
        command.Parameters.AddWithValue("$now", clock.GetUtcNow().ToUnixTimeSeconds());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string Key(string? variant) => variant?.Trim().ToUpper(CultureInfo.InvariantCulture) ?? "";
}
