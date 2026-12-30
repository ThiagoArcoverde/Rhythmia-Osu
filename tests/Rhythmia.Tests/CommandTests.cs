using System.Net;
using System.Text.Json;
using Discord;
using Discord.Interactions;
using Discord.WebSocket;
using Rhythmia.Api;
using Rhythmia.Cards;
using Rhythmia.Commands;
using Rhythmia.Configuration;
using Rhythmia.Persistence;
using Rhythmia.Profiles;

namespace Rhythmia.Tests;

[CollectionDefinition("Environment", DisableParallelization = true)]
public sealed class EnvironmentCollection;

[Collection("Environment")]
public sealed class CommandTests
{
    [Fact]
    public void EnvironmentDefaultsAndExplicitValues()
    {
        WithEnvironment(() =>
        {
            Environment.SetEnvironmentVariable("DISCORD_TOKEN", "offline-placeholder");
            var defaults = BotSettings.FromEnvironment();
            Assert.Equal("data/rhythmia.db", defaults.SqlitePath);
            Assert.Equal(TimeSpan.FromSeconds(300), defaults.CacheTtl);
            Assert.Null(defaults.DiscordGuildId);
            Assert.Null(defaults.OsuApiKey);
            Environment.SetEnvironmentVariable("CACHE_TTL_SECONDS", "42");
            Environment.SetEnvironmentVariable("DISCORD_GUILD_ID", ulong.MaxValue.ToString());
            Environment.SetEnvironmentVariable("SQLITE_PATH", "data/custom.db");
            Environment.SetEnvironmentVariable("OSU_API_KEY", "offline-placeholder");
            var explicitSettings = BotSettings.FromEnvironment();
            Assert.Equal(TimeSpan.FromSeconds(42), explicitSettings.CacheTtl);
            Assert.Equal(ulong.MaxValue, explicitSettings.DiscordGuildId);
            Assert.Equal("data/custom.db", explicitSettings.SqlitePath);
            Assert.NotNull(explicitSettings.OsuApiKey);
        });
    }

    [Theory]
    [InlineData("DISCORD_TOKEN", "")]
    [InlineData("CACHE_TTL_SECONDS", "0")]
    [InlineData("CACHE_TTL_SECONDS", "-1")]
    [InlineData("CACHE_TTL_SECONDS", "1.5")]
    [InlineData("CACHE_TTL_SECONDS", "999999999999999999")]
    [InlineData("DISCORD_GUILD_ID", "0")]
    [InlineData("DISCORD_GUILD_ID", "-1")]
    [InlineData("DISCORD_GUILD_ID", "not-a-guild")]
    public void InvalidEnvironmentIsRejected(string name, string value)
    {
        WithEnvironment(() =>
        {
            Environment.SetEnvironmentVariable("DISCORD_TOKEN", "offline-placeholder");
            Environment.SetEnvironmentVariable(name, value);
            Assert.Throws<InvalidOperationException>(() => BotSettings.FromEnvironment());
        });
    }

    [Fact]
    public void MissingFactsStayMissingAndUnknownFactsArePreserved()
    {
        Assert.Equal("Não informado", DiscordText.Facts(default));
        using var document = JsonDocument.Parse("""{"custom_axis":{"score":12.5,"known":true},"labels":["rápido","preciso"]}""");
        var text = DiscordText.Facts(document.RootElement);
        Assert.Contains("custom\\_axis", text);
        Assert.Contains("12.5", text);
        Assert.Contains("Sim", text);
        Assert.Contains("rápido", text);
        Assert.DoesNotContain("aim", text);
    }

    [Fact]
    public void FormattingEscapesMentionsMarkdownAndBoundsAllEmbedFields()
    {
        Assert.Equal("＠everyone \\*nome\\*", DiscordText.Safe("@everyone *nome*\n"));
        Assert.Equal("Não informado", DiscordText.Number(double.NaN));
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(
            Enumerable.Range(0, 1000).ToDictionary(i => "property_" + i, _ => new string('*', 2000))));
        var facts = DiscordText.Facts(document.RootElement);
        Assert.InRange(facts.Length, 1, 850);
        var embed = new EmbedBuilder().WithTitle(DiscordText.Safe(new string('*', 2000), 200));
        foreach (var name in new[] { "Habilidade", "Confiança", "Demonstrada", "Características", "Resumo" })
            embed.AddField(name, facts);
        var built = embed.Build();
        Assert.True(built.Length < 6000);
        Assert.All(built.Fields, field => Assert.InRange(field.Value.Length, 1, 1024));
    }

    [Theory]
    [InlineData("https://a.ppy.sh/123", true)]
    [InlineData("https://A.PPY.SH/123", true)]
    [InlineData("http://a.ppy.sh/123", false)]
    [InlineData("https://a.ppy.sh.evil.test/123", false)]
    [InlineData("https://a.ppy.sh@evil.test/123", false)]
    [InlineData("https://evil.test@a.ppy.sh/123", false)]
    [InlineData("https://a.ppy.sh:444/123", false)]
    [InlineData("https://127.0.0.1/123", false)]
    [InlineData("/relative", false)]
    public void AvatarHostIsStrictlyAllowlisted(string url, bool allowed) =>
        Assert.Equal(allowed, AvatarDownloader.IsAllowed(url));

    [Fact]
    public async Task RejectedAvatarFallsBackWithoutNetwork()
    {
        using var downloader = new AvatarDownloader();
        Assert.Null(await downloader.DownloadAsync("https://127.0.0.1/private"));
        Assert.Null(await downloader.DownloadAsync(null));
    }

    [Fact]
    public async Task BeatmapCoverDownloadsUseSetIdAndRejectUnavailableOrOversizedImages()
    {
        var handler = new CoverHandler();
        using var downloader = new AvatarDownloader(handler);
        Assert.Null(await downloader.DownloadBeatmapCoverAsync(null));
        Assert.Null(await downloader.DownloadBeatmapCoverAsync(0));
        Assert.Empty(handler.Urls);
        Assert.Equal(new byte[] { 1, 2, 3 }, await downloader.DownloadBeatmapCoverAsync(1129819));
        Assert.Equal("https://assets.ppy.sh/beatmaps/1129819/covers/list@2x.jpg", handler.Urls[0]);
        Assert.Null(await downloader.DownloadBeatmapCoverAsync(404));
        Assert.Null(await downloader.DownloadBeatmapCoverAsync(999));
        Assert.Null(await downloader.DownloadBeatmapCoverAsync(998));
    }

    private sealed class CoverHandler : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Urls.Add(url);
            var response = new HttpResponseMessage(url.Contains("/404/") ? HttpStatusCode.NotFound : HttpStatusCode.OK);
            response.Content = new ByteArrayContent(url.Contains("/999/") ? new byte[1024 * 1024 + 1] : [1, 2, 3]);
            response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(
                url.Contains("/998/") ? "text/plain" : "image/jpeg");
            return Task.FromResult(response);
        }
    }

    [Fact]
    public async Task SlashModulesRegisterOfflineWithRequiredAndOptionalPortugueseOptions()
    {
        using var client = new DiscordSocketClient();
        using var interactions = new InteractionService(client.Rest);
        using var http = new HttpClient();
        using var api = new OsuApiClient(http);
        using var avatars = new AvatarDownloader();
        var store = new ProfileStore(Path.Combine(AppContext.BaseDirectory, "command-metadata.db"));
        var services = new BotServices(new ProfileService(store, api), api, new SkillCardRenderer(), avatars);
        var module = await interactions.AddModuleAsync<OsuCommands>(services);
        Assert.Equal(new[] { "cadastrar", "overview", "perfil", "skills" },
            module.SlashCommands.Select(command => command.Name).Order().ToArray());
        Assert.All(module.SlashCommands, command => Assert.Equal(RunMode.Async, command.RunMode));
        var registration = module.SlashCommands.Single(command => command.Name == "cadastrar");
        var required = Assert.Single(registration.Parameters);
        Assert.Equal("usuario_osu", required.Name);
        Assert.True(required.IsRequired);
        foreach (var command in module.SlashCommands.Where(command => command.Name != "cadastrar"))
        {
            var optional = Assert.Single(command.Parameters);
            Assert.Equal("usuario", optional.Name);
            Assert.False(optional.IsRequired);
            Assert.Equal(ApplicationCommandOptionType.User, optional.DiscordOptionType);
        }
    }

    private static void WithEnvironment(Action action)
    {
        string[] names = ["DISCORD_TOKEN", "OSU_API_KEY", "SQLITE_PATH", "CACHE_TTL_SECONDS", "DISCORD_GUILD_ID"];
        var previous = names.ToDictionary(name => name, Environment.GetEnvironmentVariable);
        try
        {
            foreach (var name in names) Environment.SetEnvironmentVariable(name, null);
            action();
        }
        finally
        {
            foreach (var name in names) Environment.SetEnvironmentVariable(name, previous[name]);
        }
    }

}
