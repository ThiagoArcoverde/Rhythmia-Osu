using Discord;
using Discord.Interactions;
using Rhythmia.Api;
using Rhythmia.Cards;
using Rhythmia.Profiles;

namespace Rhythmia.Commands;

public sealed class OsuCommands(ProfileService profiles, IOsuApi api, SkillCardRenderer cards,
    AvatarDownloader avatars) : InteractionModuleBase<SocketInteractionContext>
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
            var embed = NewEmbed("Perfil", profile.Username ?? username)
                .AddField("Ranking global", DiscordText.Integer(profile.GlobalRank), true)
                .AddField("PP", DiscordText.Number(profile.Pp), true)
                .AddField("Habilidade", DiscordText.Facts(profile.Ability))
                .AddField("Confiança", DiscordText.Facts(profile.Confidence))
                .AddField("Habilidade demonstrada", DiscordText.Facts(profile.Demonstrated))
                .AddField("Características", DiscordText.Facts(profile.Traits))
                .AddField("Data do cálculo", profile.ComputedAt?.ToUniversalTime().ToString("dd/MM/yyyy HH:mm 'UTC'") ?? "Não informado");
            var png = cards.RenderProfile(profile with { Username = profile.Username ?? username });
            using var image = new MemoryStream(png, writable: false);
            embed.WithImageUrl("attachment://perfil.png");
            await FollowupWithFileAsync(image, "perfil.png", embed: embed.Build(), allowedMentions: AllowedMentions.None);
        });

    [SlashCommand("overview", "Veja um resumo do jogador cadastrado.", runMode: RunMode.Async)]
    public Task OverviewAsync([Summary("usuario", "Usuário do Discord com cadastro no Rhythmia.")] IUser? user = null) =>
        RunAsync(async () =>
        {
            var username = await profiles.SelectAsync(Context.User.Id, user?.Id);
            var overview = await api.GetOverviewAsync(username);
            var embed = NewEmbed("Resumo", overview.Username ?? username)
                .AddField("País", DiscordText.Safe(overview.CountryCode, 30), true)
                .AddField("Ranking global", DiscordText.Integer(overview.GlobalRank), true)
                .AddField("Ranking no país", DiscordText.Integer(overview.CountryRank), true)
                .AddField("PP", DiscordText.Number(overview.Pp), true)
                .AddField("Precisão", DiscordText.Number(overview.Accuracy, "%"), true)
                .AddField("Jogadas", DiscordText.Integer(overview.PlayCount), true)
                .AddField("Resumo", DiscordText.Facts(overview.Summary));
            if (AvatarDownloader.IsAllowed(overview.AvatarUrl) && overview.AvatarUrl!.Length <= 2048)
                embed.WithThumbnailUrl(overview.AvatarUrl);
            var avatar = await avatars.DownloadAsync(overview.AvatarUrl);
            var png = cards.RenderOverview(overview with { Username = overview.Username ?? username }, avatar);
            using var image = new MemoryStream(png, writable: false);
            embed.WithImageUrl("attachment://overview.png");
            await FollowupWithFileAsync(image, "overview.png", embed: embed.Build(), allowedMentions: AllowedMentions.None);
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
            var coverTasks = setIds.Select(id => avatars.DownloadBeatmapCoverAsync(id)).ToArray();
            await Task.WhenAll(coverTasks);
            var covers = setIds.Zip(coverTasks, (id, task) => (id, task.Result))
                .Where(item => item.Result is not null)
                .ToDictionary(item => item.id, item => item.Result!);
            var png = cards.Render(skills, overview, await avatarTask, recentPlays, covers);
            using var image = new MemoryStream(png, writable: false);
            await FollowupWithFileAsync(image, "habilidades.png",
                text: $"Habilidades de **{DiscordText.Safe(overview.Username ?? username, 200)}**.",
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

    private async Task RunAsync(Func<Task> action, bool ephemeral = false)
    {
        try
        {
            await DeferAsync(ephemeral);
            await action();
        }
        catch (ProfileSelectionException exception)
        {
            await ErrorAsync(DiscordText.Safe(exception.Message, 500));
        }
        catch (ApiException exception)
        {
            await ErrorAsync(DiscordText.Safe(exception.Message, 1000));
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Falha no comando: {exception.GetType().Name}");
            await ErrorAsync("Não foi possível concluir o comando. Tente novamente mais tarde.");
        }
    }

    private async Task ErrorAsync(string message)
    {
        try
        {
            if (Context.Interaction.HasResponded)
                await FollowupAsync(message, ephemeral: true, allowedMentions: AllowedMentions.None);
            else
                await RespondAsync(message, ephemeral: true, allowedMentions: AllowedMentions.None);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Falha ao responder: {exception.GetType().Name}");
        }
    }

    private static EmbedBuilder NewEmbed(string title, string username) =>
        new EmbedBuilder().WithTitle($"{title} — {DiscordText.Safe(username, 200)}")
            .WithColor(new Color(255, 102, 170)).WithFooter("Rhythmia • osu!");
}
