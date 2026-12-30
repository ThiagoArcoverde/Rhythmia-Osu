using System.Text.Json;
using Discord;
using Discord.Interactions;
using Rhythmia.Api;
using Rhythmia.Cards;
using Rhythmia.Profiles;

namespace Rhythmia.Commands;

public sealed class OsuCommands(ProfileService profiles, IOsuApi api, SkillCardRenderer cards,
    AvatarDownloader avatars) : OsuModuleBase
{
    [SlashCommand("cadastrar", "Associe seu usuário do osu! à sua conta do Discord.", runMode: RunMode.Async)]
    public Task RegisterAsync([Summary("usuario_osu", "Nome do seu usuário no osu!.")] string username) =>
        RunAsync(async () =>
        {
            var registered = await profiles.RegisterAsync(Context.User.Id, username);
            await FollowupAsync($"Cadastro salvo para **{DiscordText.Safe(registered, 200)}**.",
                ephemeral: true, allowedMentions: AllowedMentions.None);
        }, ephemeral: true);

    [SlashCommand("perfil", "Veja a análise do perfil cadastrado.", runMode: RunMode.Async)]
    public Task ProfileAsync([Summary("usuario", "Usuário do Discord com cadastro no Rhythmia.")] IUser? user = null) =>
        RunAsync(async () =>
        {
            var username = await profiles.SelectAsync(Context.User.Id, user?.Id);
            var profile = await api.GetProfileAsync(username);
            var avatar = await avatars.DownloadAvatarAsync(profile.UserId);
            var png = ProfileCardRenderer.Render(profile with { Username = profile.Username ?? username }, avatar);
            using var image = new MemoryStream(png, writable: false);
            // Outside an embed Discord shows the card much larger.
            await FollowupWithFileAsync(image, "perfil.png",
                text: $"Perfil de **{DiscordText.Safe(profile.Username ?? username, 200)}**." + DiscordText.StaleNotice(profile),
                allowedMentions: AllowedMentions.None);
        });

    [SlashCommand("overview", "Veja um resumo do jogador cadastrado.", runMode: RunMode.Async)]
    public Task OverviewAsync([Summary("usuario", "Usuário do Discord com cadastro no Rhythmia.")] IUser? user = null) =>
        RunAsync(async () =>
        {
            var username = await profiles.SelectAsync(Context.User.Id, user?.Id);
            var overview = await api.GetOverviewAsync(username);
            var avatar = avatars.DownloadAsync(overview.AvatarUrl);
            var newest = avatars.DownloadBeatmapBannerAsync(PlaySetId(overview.Summary, "newest"));
            var oldest = avatars.DownloadBeatmapBannerAsync(PlaySetId(overview.Summary, "oldest"));
            var png = OverviewCardRenderer.Render(overview with { Username = overview.Username ?? username },
                await avatar, await newest, await oldest);
            using var image = new MemoryStream(png, writable: false);
            await FollowupWithFileAsync(image, "overview.png",
                text: $"Resumo de **{DiscordText.Safe(overview.Username ?? username, 200)}**." + DiscordText.StaleNotice(overview),
                allowedMentions: AllowedMentions.None);
        });

    [SlashCommand("skills", "Veja o cartão de habilidades do jogador cadastrado.", runMode: RunMode.Async)]
    public Task SkillsAsync([Summary("usuario", "Usuário do Discord com cadastro no Rhythmia.")] IUser? user = null) =>
        RunAsync(async () =>
        {
            var username = await profiles.SelectAsync(Context.User.Id, user?.Id);
            var (skills, overview, recentPlays) = await LoadSkillCardDataAsync(api, username);
            var avatarTask = avatars.DownloadAsync(overview.AvatarUrl);
            var setIds = recentPlays?.Where(play => play.SetId is > 0)
                .Select(play => play.SetId!.Value).Distinct().ToArray() ?? [];
            var coverTasks = setIds.Select(id => avatars.DownloadBeatmapBannerAsync(id)).ToArray();
            await Task.WhenAll(coverTasks);
            var covers = setIds.Zip(coverTasks, (id, task) => (id, task.Result))
                .Where(item => item.Result is not null)
                .ToDictionary(item => item.id, item => item.Result!);
            var png = cards.Render(skills, overview, await avatarTask, recentPlays, covers);
            using var image = new MemoryStream(png, writable: false);
            await FollowupWithFileAsync(image, "habilidades.png",
                text: $"Habilidades de **{DiscordText.Safe(overview.Username ?? username, 200)}**." + DiscordText.StaleNotice(skills, overview),
                allowedMentions: AllowedMentions.None);
        });

    // Only the skills are essential: the card is still sent when the other lookups fail.
    public static async Task<(SkillSummary Skills, PlayerOverview Overview, IReadOnlyList<RecentPlay>? RecentPlays)>
        LoadSkillCardDataAsync(IOsuApi api, string username)
    {
        var skillsTask = api.GetSkillsAsync(username);
        var overviewTask = OptionalAsync(api.GetOverviewAsync(username), "Resumo indisponível");
        var recentTask = OptionalAsync(api.GetRecentPlaysAsync(username), "Partidas recentes indisponíveis");
        var skills = await skillsTask;
        var overview = await overviewTask ?? new PlayerOverview { Username = username };
        var recent = await recentTask;
        return (skills, overview, recent?.Items!.OrderByDescending(play => play.EndedAt).Take(3).ToArray());
    }

    private static async Task<T?> OptionalAsync<T>(Task<T> lookup, string failure) where T : class
    {
        try
        {
            return await lookup;
        }
        catch (ApiException exception)
        {
            Console.Error.WriteLine($"{failure}: {exception.Message}");
            return null;
        }
    }

    private static long? PlaySetId(JsonElement summary, string play) =>
        summary.ValueKind == JsonValueKind.Object && summary.TryGetProperty(play, out var details) &&
        details.ValueKind == JsonValueKind.Object && details.TryGetProperty("set_id", out var id) &&
        id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out var value) && value > 0 ? value : null;
}
