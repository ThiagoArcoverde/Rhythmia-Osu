using Rhythmia.Configuration;

namespace Rhythmia.Tests;

public sealed class BotSettingsFileTests
{
    [Fact]
    public void FilesAndEnvironmentAreMergedInOrder()
    {
        WithDirectory(directory =>
        {
            File.WriteAllText(Path.Combine(directory, "appsettings.json"), """
                { "DiscordToken": "base-token", "SqlitePath": "base.db", "CacheTtlSeconds": "90", "DiscordGuildId": "123" }
                """);
            File.WriteAllText(Path.Combine(directory, "appsettings.Local.json"), """
                { "DiscordToken": "local-token", "SqlitePath": "local.db", "OsuApiKey": "local-key" }
                """);

            var settings = BotSettings.FromAppSettings(directory, name => name == "SQLITE_PATH" ? "environment.db" : null);

            Assert.Equal("local-token", settings.DiscordToken);
            Assert.Equal("local-key", settings.OsuApiKey);
            Assert.Equal("environment.db", settings.SqlitePath);
            Assert.Equal(TimeSpan.FromSeconds(90), settings.CacheTtl);
            Assert.Equal(123UL, settings.DiscordGuildId);

            var overriddenToken = BotSettings.FromAppSettings(directory,
                name => name == "DISCORD_TOKEN" ? "environment-token" : null);
            Assert.Equal("environment-token", overriddenToken.DiscordToken);
        });
    }

    [Fact]
    public void MissingFilesUseEnvironmentAndBuiltInDefaults()
    {
        WithDirectory(directory =>
        {
            var settings = BotSettings.FromAppSettings(directory, name => name == "DISCORD_TOKEN" ? "environment-token" : null);

            Assert.Equal("environment-token", settings.DiscordToken);
            Assert.Equal("data/rhythmia.db", settings.SqlitePath);
            Assert.Equal(TimeSpan.FromSeconds(300), settings.CacheTtl);
            Assert.Null(settings.DiscordGuildId);
        });
    }

    [Theory]
    [InlineData("{ invalid json")]
    [InlineData("{ \"DiscordToken\": 123 }")]
    [InlineData("null")]
    public void InvalidSettingsFileFailsExplicitly(string json)
    {
        WithDirectory(directory =>
        {
            File.WriteAllText(Path.Combine(directory, "appsettings.Local.json"), json);
            var error = Assert.Throws<InvalidOperationException>(() => BotSettings.FromAppSettings(directory, _ => null));
            Assert.Contains("appsettings.Local.json", error.Message);
        });
    }

    [Theory]
    [InlineData("{ \"DiscordToken\": \"token\", \"CacheTtlSeconds\": \"0\" }")]
    [InlineData("{ \"DiscordToken\": \"token\", \"DiscordGuildId\": \"invalid\" }")]
    [InlineData("{ \"DiscordToken\": \"\" }")]
    public void InvalidValuesAreRejected(string json)
    {
        WithDirectory(directory =>
        {
            File.WriteAllText(Path.Combine(directory, "appsettings.Local.json"), json);
            Assert.Throws<InvalidOperationException>(() => BotSettings.FromAppSettings(directory, _ => null));
        });
    }

    private static void WithDirectory(Action<string> action)
    {
        var directory = Path.Combine(Path.GetTempPath(), "rhythmia-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try { action(directory); }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
