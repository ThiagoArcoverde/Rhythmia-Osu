using System.Globalization;

namespace Rhythmia.Configuration;

public sealed record BotSettings(string DiscordToken, string? OsuApiKey, string SqlitePath,
    TimeSpan CacheTtl, ulong? DiscordGuildId)
{
    public static BotSettings FromEnvironment()
    {
        var token = Environment.GetEnvironmentVariable("DISCORD_TOKEN");
        if (string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException("Configure DISCORD_TOKEN antes de iniciar o bot.");

        var ttlText = Environment.GetEnvironmentVariable("CACHE_TTL_SECONDS");
        var ttl = 300;
        if (!string.IsNullOrWhiteSpace(ttlText) &&
            (!int.TryParse(ttlText, NumberStyles.None, CultureInfo.InvariantCulture, out ttl) || ttl <= 0))
            throw new InvalidOperationException("CACHE_TTL_SECONDS deve ser um inteiro positivo.");

        ulong? guild = null;
        var guildText = Environment.GetEnvironmentVariable("DISCORD_GUILD_ID");
        if (!string.IsNullOrWhiteSpace(guildText))
        {
            if (!ulong.TryParse(guildText, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id == 0)
                throw new InvalidOperationException("DISCORD_GUILD_ID deve ser um identificador válido.");
            guild = id;
        }

        var path = Environment.GetEnvironmentVariable("SQLITE_PATH");
        return new(token, Environment.GetEnvironmentVariable("OSU_API_KEY"),
            string.IsNullOrWhiteSpace(path) ? "data/rhythmia.db" : path,
            TimeSpan.FromSeconds(ttl), guild);
    }
}
