    using System.Globalization;
using System.Text.Json;

namespace Rhythmia.Configuration;

public sealed record BotSettings(string DiscordToken, string? OsuApiKey, string SqlitePath,
    TimeSpan CacheTtl, ulong? DiscordGuildId)
{
    public static BotSettings FromEnvironment() => FromValues(Environment.GetEnvironmentVariable);

    public static BotSettings FromAppSettings(string directory, Func<string, string?>? environment = null)
    {
        var defaults = ReadSettings(Path.Combine(directory, "appsettings.json"));
        var local = ReadSettings(Path.Combine(directory, "appsettings.Local.json"));
        environment ??= Environment.GetEnvironmentVariable;

        return FromValues(name => environment(name) ?? name switch
        {
            "DISCORD_TOKEN" => local.DiscordToken ?? defaults.DiscordToken,
            "OSU_API_KEY" => local.OsuApiKey ?? defaults.OsuApiKey,
            "SQLITE_PATH" => local.SqlitePath ?? defaults.SqlitePath,
            "CACHE_TTL_SECONDS" => local.CacheTtlSeconds ?? defaults.CacheTtlSeconds,
            "DISCORD_GUILD_ID" => local.DiscordGuildId ?? defaults.DiscordGuildId,
            _ => null
        });
    }

    private static FileSettings ReadSettings(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize<FileSettings>(stream, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            }) ?? throw new InvalidOperationException($"O arquivo {Path.GetFileName(path)} deve conter um objeto JSON.");
        }
        catch (FileNotFoundException) { return new FileSettings(); }
        catch (DirectoryNotFoundException) { return new FileSettings(); }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"O arquivo {Path.GetFileName(path)} contém JSON inválido ou valores com tipo incorreto.", exception);
        }
        catch (IOException exception)
        {
            throw new InvalidOperationException($"Não foi possível ler {Path.GetFileName(path)}.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new InvalidOperationException($"Sem permissão para ler {Path.GetFileName(path)}.", exception);
        }
    }

    private static BotSettings FromValues(Func<string, string?> getValue)
    {
        var token = getValue("DISCORD_TOKEN");
        if (string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException("Configure DISCORD_TOKEN ou DiscordToken em appsettings.Local.json antes de iniciar o bot.");

        var ttlText = getValue("CACHE_TTL_SECONDS");
        var ttl = 300;
        if (!string.IsNullOrWhiteSpace(ttlText) &&
            (!int.TryParse(ttlText, NumberStyles.None, CultureInfo.InvariantCulture, out ttl) || ttl <= 0))
            throw new InvalidOperationException("CACHE_TTL_SECONDS deve ser um inteiro positivo.");

        ulong? guild = null;
        var guildText = getValue("DISCORD_GUILD_ID");
        if (!string.IsNullOrWhiteSpace(guildText))
        {
            if (!ulong.TryParse(guildText, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id == 0)
                throw new InvalidOperationException("DISCORD_GUILD_ID deve ser um identificador válido.");
            guild = id;
        }

        var path = getValue("SQLITE_PATH");
        return new(token, getValue("OSU_API_KEY"),
            string.IsNullOrWhiteSpace(path) ? "data/rhythmia.db" : path,
            TimeSpan.FromSeconds(ttl), guild);
    }

    private sealed class FileSettings
    {
        public string? DiscordToken { get; set; }
        public string? OsuApiKey { get; set; }
        public string? SqlitePath { get; set; }
        public string? CacheTtlSeconds { get; set; }
        public string? DiscordGuildId { get; set; }
    }
}
