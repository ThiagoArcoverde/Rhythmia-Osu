    using System.Globalization;
using System.Text.Json;

namespace Rhythmia.Configuration;

public sealed record BotSettings(string DiscordToken, string? OsuApiKey, string SqlitePath,
    TimeSpan CacheTtl, ulong? DiscordGuildId, TimeSpan ImageCacheMaxUnused, long ImageCacheMaxBytes)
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
            "IMAGE_CACHE_DAYS" => local.ImageCacheDays ?? defaults.ImageCacheDays,
            "IMAGE_CACHE_MAX_MB" => local.ImageCacheMaxMb ?? defaults.ImageCacheMaxMb,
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

        var ttl = ReadPositive(getValue, "CACHE_TTL_SECONDS", 300);
        var imageDays = ReadPositive(getValue, "IMAGE_CACHE_DAYS", 60);
        var imageMegabytes = ReadPositive(getValue, "IMAGE_CACHE_MAX_MB", 2048);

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
            TimeSpan.FromSeconds(ttl), guild, TimeSpan.FromDays(Math.Min(imageDays, 36500)), imageMegabytes * 1024L * 1024L);
    }

    private static int ReadPositive(Func<string, string?> getValue, string name, int fallback)
    {
        var text = getValue(name);
        if (string.IsNullOrWhiteSpace(text)) return fallback;
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0
            ? value : throw new InvalidOperationException($"{name} deve ser um inteiro positivo.");
    }

    private sealed class FileSettings
    {
        public string? DiscordToken { get; set; }
        public string? OsuApiKey { get; set; }
        public string? SqlitePath { get; set; }
        public string? CacheTtlSeconds { get; set; }
        public string? DiscordGuildId { get; set; }
        public string? ImageCacheDays { get; set; }
        public string? ImageCacheMaxMb { get; set; }
    }
}
